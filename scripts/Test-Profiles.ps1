# Run from Windows PowerShell (STA) after a Release build.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$dir = (Resolve-Path "$PSScriptRoot\..\output\Release").Path
# Simulate the host's assembly redirects when running outside devenv.
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.Reflection;
public static class ProfileTestHost
{
  public static void Resolve(string directory)
  {
    AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
    {
      string path = Path.Combine(directory, new AssemblyName(args.Name).Name + ".dll");
      return File.Exists(path) ? Assembly.LoadFrom(path) : null;
    };
  }
}
'@
[ProfileTestHost]::Resolve($dir)
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -property installationPath
[ProfileTestHost]::Resolve("$vs\Common7\IDE\PublicAssemblies")
[ProfileTestHost]::Resolve("$vs\Common7\IDE\PrivateAssemblies")
$a = [Reflection.Assembly]::LoadFrom("$dir\VsLinuxDebugger.dll")
$static = [Reflection.BindingFlags]'NonPublic,Static'
$instance = [Reflection.BindingFlags]'NonPublic,Instance'
$archive = $a.GetType('VsLinuxDebugger.Profiles.ProfileArchive')
$export = $archive.GetMethod('Export', $static)
$parse = $archive.GetMethod('Parse', $static)
$open = $archive.GetMethod('Open', $instance)
$store = $a.GetType('VsLinuxDebugger.Profiles.ProfileStore')
$root = Join-Path $env:TEMP ([guid]::NewGuid().ToString())
$null = New-Item -ItemType Directory -Path $root

function Assert-ProfileTest($success, $description) {
  if (!$success) {
    throw $description }
  Write-Output "Passed $description"
}

try {
  $type = $a.GetType('Xeno.VsLinuxDebug.OptionsPages.OptionsPage', $true)
  # The Settings command passes the type GUID to Visual Studio on both versions.
  Add-Type -AssemblyName System.IO.Compression.FileSystem

  $vsix = [IO.Compression.ZipFile]::OpenRead("$dir\VsLinuxDebugger.vsix")

  try {
    function Read-VsixEntry([string]$name) {
      $reader = [IO.StreamReader]::new($vsix.GetEntry($name).Open())
      try { $reader.ReadToEnd() } finally { $reader.Dispose() }
    }

    $pkgdef = Read-VsixEntry 'VsLinuxDebugger.pkgdef'
    $registration = Read-VsixEntry 'LinuxDebugger.registration.json' | ConvertFrom-Json
    $category = $registration.categories.'linuxDebugger.general'
    Assert-ProfileTest ($pkgdef.Contains('"Page"="' + $type.GUID.ToString('B') + '"')) 'classic options page matches Settings command'
    Assert-ProfileTest ($type.GUID -eq [guid]$category.legacyOptionPageId -and
      $pkgdef.Contains('"UnifiedSettingsCategoryMoniker"="linuxDebugger.general"')) 'unified settings maps to the same options page'
  }
  finally { $vsix.Dispose() }

  # Supply synthetic legacy values without opening the user's actual VS settings.
  $page = [Runtime.Serialization.FormatterServices]::GetUninitializedObject($type)
  [GC]::SuppressFinalize($page)
  $page.HostIp = 'example.test'
  $page.HostPort = 2222
  $page.UserName = 'test'
  $page.UserPass = 'synthetic-test-password'
  $page.RemoteDeployBasePath = './upload'
  $page.RemoteDotNetPath = 'dotnet'
  $page.RemoteVsDbgRootPath = '~/.vs-debugger'
  $p = [VsLinuxDebugger.Profiles.RemoteProfile].GetMethod('Migrate', $static).Invoke($null, @($page))

  Assert-ProfileTest ($p.Name -eq 'Default' -and $p.HostIp -eq $page.HostIp -and $p.HostPort -eq 2222 -and $p.UserPass -eq $page.UserPass) 'legacy settings migration'

  $p.UserPass = 'synthetic-test-password'
  $p.UserPrivateKeyPassword = 'synthetic-passphrase'
  $p.UserPrivateKeyEnabled = $true
  $p.UserPrivateKeyPath = "$root\test.key"
  [IO.File]::WriteAllText($p.UserPrivateKeyPath, '-----BEGIN OPENSSH PRIVATE KEY-----test-only')
  $profiles = [VsLinuxDebugger.Profiles.RemoteProfile[]]@($p)
  $password = 'test-archive-passphrase'
  $public = $export.Invoke($null, @($profiles, $false, $false, $false, ''))
  $text = [Text.Encoding]::UTF8.GetString($public)

  Assert-ProfileTest ($text.Contains('Default') -and $text -notmatch 'synthetic|test.key|privateKeys') 'redacted export'

  $plain = $export.Invoke($null, @($profiles, $false, $true, $true, ''))
  $text = [Text.Encoding]::UTF8.GetString($plain)

  Assert-ProfileTest ($text.Contains($p.UserPass) -and $text.Contains($p.UserPrivateKeyPassword) -and !$text.Contains('encryptedProfiles')) 'plain text credentials'

  $restored = $open.Invoke($parse.Invoke($null, (,$plain)), (,$null))
  Assert-ProfileTest ($restored.Profiles[0].UserPass -eq $p.UserPass -and [Text.Encoding]::UTF8.GetString($restored.PrivateKeys[$p.Id]) -eq [IO.File]::ReadAllText($p.UserPrivateKeyPath)) 'plain text credential round trip'
  $bytes = $export.Invoke($null, @($profiles, $false, $true, $true, $password))
  Assert-ProfileTest ([Text.Encoding]::UTF8.GetString($bytes) -notmatch 'synthetic|Default|test.key') 'encrypted JSON'
  $data = $parse.Invoke($null, (,$bytes))
  $result = $open.Invoke($data, @($password))
  Assert-ProfileTest ($result.Profiles[0].UserPass -eq $p.UserPass -and $result.Profiles[0].UserPrivateKeyPassword -eq $p.UserPrivateKeyPassword -and $result.PrivateKeys[$p.Id].Length -eq (Get-Item $p.UserPrivateKeyPath).Length) 'credential round trip'
  $data.EncryptedProfiles[0] = $data.EncryptedProfiles[0] -bxor 1
  $rejected = $false
  try { $open.Invoke($data, @($password)) }
  catch { $rejected = $_.Exception.ToString().Contains('damaged export') }
  Assert-ProfileTest $rejected 'tampered archive rejection'
  $restore = $archive.GetMethod('RestoreKey', $static)
  $restore.Invoke($null, @("$root\restored.key", $result.PrivateKeys[$p.Id]))
  Assert-ProfileTest ((Get-Acl "$root\restored.key").AreAccessRulesProtected) 'restored key ACL'
  $p.HostPort = 65536
  $rejected = $false
  try { $export.Invoke($null, @($profiles, $false, $false, $false, '')) }
  catch { $rejected = $_.Exception.ToString().Contains('SSH port') }
  Assert-ProfileTest $rejected 'invalid port rejection'
  $p.HostPort = 2222
  $factory = [Func[VsLinuxDebugger.Profiles.RemoteProfile]]{ $p }
  $saved = $store.GetConstructors($instance)[0].Invoke(@($factory, $root.PSObject.BaseObject))
  $reload = $store.GetConstructors($instance)[0].Invoke(@($null, $root.PSObject.BaseObject))
  $current = $store.GetProperty('Current', $instance).GetValue($reload)
  Assert-ProfileTest ($current.ActiveProfileId -eq $p.Id -and $current.Profiles[0].UserPass -eq $p.UserPass) 'one-time initialization and protected reload'
  $manager = $a.GetType('VsLinuxDebugger.Profiles.ProfileManager')
  $window = $manager.GetConstructors($instance)[0].Invoke(@($reload, $null, $false))
  $manager.GetMethod('Duplicate', $instance).Invoke($window, @($null, $null))
  $draft = $manager.GetField('_draft', $instance).GetValue($window)
  Assert-ProfileTest ($draft.Profiles[1].Name -eq 'Default (2)' -and $draft.ActiveProfileId -eq $p.Id) 'WPF duplicate and active profile isolation'
  $manager.GetMethod('SetActive', $instance).Invoke($window, @($null, $null))
  Assert-ProfileTest ($draft.ActiveProfileId -eq $draft.Profiles[1].Id -and $current.Profiles.Count -eq 1) 'uncommitted changes stay isolated'
  $draft.Profiles[1].Name = 'DEFAULT'
  $rejected = $false
  try { $draft.GetType().GetMethod('Validate', $instance).Invoke($draft, $null) }
  catch { $rejected = $_.Exception.ToString().Contains('unique') }
  Assert-ProfileTest $rejected 'case-insensitive duplicate rejection'
  $draft.Profiles[1].Name = 'Other'
  $store.GetMethod('Commit', $instance).Invoke($reload, @($draft))
  $persisted = $store.GetConstructors($instance)[0].Invoke(@($null, $root.PSObject.BaseObject))
  $set = $store.GetProperty('Current', $instance).GetValue($persisted)
  Assert-ProfileTest ($set.ActiveProfileId -eq $draft.Profiles[1].Id -and $set.Profiles[1].HostPort -eq 2222) 'active selection and nonstandard port persistence'
  $rejected = $false
  try { $store.GetMethod('Commit', $instance).Invoke($saved, @($current)) }
  catch { $rejected = $_.Exception.ToString().Contains('another Visual Studio instance') }
  Assert-ProfileTest $rejected 'stale instance protection'
  $window.Close()

  $solution = $a.GetType('VsLinuxDebugger.Profiles.SolutionProfile')
  $resolve = $solution.GetMethod('Resolve', $instance)
  $load = $solution.GetMethod('Load', $instance)
  $save = $solution.GetMethod('Save', $instance)
  $commit = $solution.GetMethod('Commit', $instance)
  $first = [Activator]::CreateInstance($solution)
  $second = [Activator]::CreateInstance($solution)
  $globalId = $set.ActiveProfileId
  Assert-ProfileTest ($resolve.Invoke($first, @($set)).Id -eq $globalId) 'new solution uses global choice'
  $choice = $set.GetType().GetMethod('Copy', $instance).Invoke($set, $null)
  $choice.ActiveProfileId = $p.Id
  $commit.Invoke($first, @($persisted, $choice))
  $set = $store.GetProperty('Current', $instance).GetValue($persisted)
  Assert-ProfileTest ($set.ActiveProfileId -eq $globalId -and $resolve.Invoke($first, @($set)).Id -eq $p.Id) 'solution selection preserves global choice'
  $stream = [IO.MemoryStream]::new()
  $save.Invoke($first, @($stream))
  Assert-ProfileTest ($stream.Length -eq 16 -and [Guid]::new($stream.ToArray()) -eq $p.Id) 'solution stream contains only the GUID'
  $stream.Position = 0
  $reopened = [Activator]::CreateInstance($solution)
  $load.Invoke($reopened, @($stream))
  $set.Profiles[0].Name = 'Renamed'
  Assert-ProfileTest ($resolve.Invoke($reopened, @($set)).Name -eq 'Renamed' -and $resolve.Invoke($second, @($set)).Id -eq $globalId) 'solution isolation and rename after reopening'
  $changed = $set.GetType().GetMethod('Copy', $instance).Invoke($set, $null)
  $changed.Profiles.RemoveAt(0)
  $store.GetMethod('Commit', $instance).Invoke($persisted, @($changed))
  $store.GetMethod('Refresh', $instance).Invoke($reload, $null)
  $set = $store.GetProperty('Current', $instance).GetValue($reload)
  Assert-ProfileTest ($null -eq $resolve.Invoke($reopened, @($set))) 'external deletion never falls back to the global target'
  $prompt = $manager.GetConstructors($instance)[0].Invoke(@($reload, $reopened, $true))
  $draft = $manager.GetField('_draft', $instance).GetValue($prompt)
  $rejected = $false
  try { $draft.GetType().GetMethod('Validate', $instance).Invoke($draft, $null) }
  catch { $rejected = $_.Exception.ToString().Contains('Set an active profile') }
  Assert-ProfileTest ($rejected -and $prompt.FindName('SelectionNotice').Visibility -eq 'Visible') 'missing profile prompt requires explicit activation'
  $manager.GetMethod('SetActive', $instance).Invoke($prompt, @($null, $null))
  $prompt.Close()
  Assert-ProfileTest ($null -eq $resolve.Invoke($reopened, @($set))) 'cancel leaves missing target unresolved'
  $commit.Invoke($reopened, @($reload, $draft))
  Assert-ProfileTest ($resolve.Invoke($reopened, @($set)).Id -eq $globalId) 'confirmed replacement resolves the target'
  $stream.Dispose()

  $repoType = $a.GetType('VsLinuxDebugger.Profiles.RepositoryProfiles')
  $discover = $repoType.GetMethod('Discover', $static)
  $repoProperty = $solution.GetProperty('Repository', $instance)
  $repoSolution = [Activator]::CreateInstance($solution)
  $null = New-Item -ItemType Directory -Path "$root\src\app" -Force
  [IO.File]::WriteAllText("$root\.git", 'gitdir: synthetic')
  $files = @("$root\src\app\app.csproj", "$root\src\app.sln")
  $emptyRepo = $discover.Invoke($null, $files)
  $repoProperty.SetValue($repoSolution, $emptyRepo)
  Assert-ProfileTest ($resolve.Invoke($repoSolution, @($set)).Id -eq $globalId) 'no config preserves the global selection'
  $example = [IO.File]::ReadAllText("$PSScriptRoot\..\docs\linuxdbg.config.example")
  [IO.File]::WriteAllText("$root\linuxdbg.config", $example)
  $repoProperty.SetValue($repoSolution, $discover.Invoke($null, @($null, $files[1])))
  Assert-ProfileTest ($resolve.Invoke($repoSolution, @($set)).Name -eq 'Development') 'documented config loads without a startup project'
  $json = @'
{
  "schemaVersion": 1,
  "defaultProfile": "Development",
  "profiles": [
    {
      "name": "Development",
      "hostIp": "dev.example.test",
      "hostPort": 2022,
      "userName": "developer",
      "credentialProfile": "other",
      "remoteDeployBasePath": "./app"
    }
  ]
}
'@
  [IO.File]::WriteAllText("$root\linuxdbg.config", $json)
  $repo = $discover.Invoke($null, $files)
  $repoProperty.SetValue($repoSolution, $repo)
  $repoProperty.SetValue($reopened, $repo)
  Assert-ProfileTest ($resolve.Invoke($reopened, @($set)).Id -eq $globalId) 'saved local choice wins over repository default'
  $target = $resolve.Invoke($repoSolution, @($set))
  Assert-ProfileTest ($target.Name -eq 'Development' -and $target.HostPort -eq 2022 -and !$target.UserPass) 'Git root discovery and repository default'
  $credentials = $repoType.GetMethod('CredentialsFor', $instance).Invoke($repo, @($target.Id, $set))
  $bound = $repoType.GetMethod('Bind', $static).Invoke($null, @($target, $credentials))
  Assert-ProfileTest ($bound.UserPass -eq $p.UserPass -and $bound.UserPrivateKeyPath -eq $p.UserPrivateKeyPath -and $bound.HostIp -eq 'dev.example.test' -and $bound.UserName -eq 'developer' -and !$target.UserPass -and $credentials.HostIp -eq 'example.test') 'credential binding leaves both sources untouched'
  $approve = $solution.GetMethod('Approve', $instance)
  $deny = [Func[string,bool]]{ param($message) return $false }
  $allow = [Func[string,bool]]{ param($message) return $message.Contains('developer@dev.example.test') -and !$message.Contains('synthetic-test-password') }
  Assert-ProfileTest (!$approve.Invoke($repoSolution, @($target, $credentials, $deny))) 'rejecting a repository target'
  Assert-ProfileTest ($approve.Invoke($repoSolution, @($target, $credentials, $allow)) -and $approve.Invoke($repoSolution, @($target, $credentials, $deny))) 'approval scoped to unchanged destination'
  $repoWindow = $manager.GetConstructors($instance)[0].Invoke(@($reload, $repoSolution, $false))
  Assert-ProfileTest (!$repoWindow.FindName('Editor').IsEnabled -and $repoWindow.FindName('Host').Text -eq 'dev.example.test') 'read-only repository preview'
  Assert-ProfileTest (!$repoWindow.FindName('Password').Password -and !$repoWindow.FindName('KeyPath').Text) 'repo preview excludes local secrets and key paths'
  $repoDraft = $manager.GetField('_draft', $instance).GetValue($repoWindow)
  $repoWindow.Close()
  $commit.Invoke($repoSolution, @($reload, $repoDraft))
  $set = $store.GetProperty('Current', $instance).GetValue($reload)
  Assert-ProfileTest ($set.Profiles.Count -eq 1 -and $set.ActiveProfileId -eq $globalId -and $resolve.Invoke($repoSolution, @($set)).Id -eq $target.Id) 'repo selection stays outside shared profile storage'

  [IO.File]::WriteAllText("$root\linuxdbg.config", $json.Replace('dev.example.test', 'changed.example.test'))
  $repoProperty.SetValue($repoSolution, $discover.Invoke($null, $files))
  $changedTarget = $resolve.Invoke($repoSolution, @($set))
  Assert-ProfileTest ($changedTarget.Id -eq $target.Id -and !$approve.Invoke($repoSolution, @($changedTarget, $credentials, $deny))) 'changed configuration requires fresh approval'
  [IO.File]::WriteAllText("$root\src\linuxdbg.config", $json.Replace('2022', '2223'))
  $repoProperty.SetValue($second, $discover.Invoke($null, $files))
  Assert-ProfileTest ($resolve.Invoke($second, @($set)).HostPort -eq 2223) 'solution configuration overrides Git root'
  $configPath = "$root\src\app\linuxdbg.config"
  [IO.File]::WriteAllText($configPath, $json.Replace('2022', '2224').Replace('other', 'missing'))
  $projectRepo = $discover.Invoke($null, $files)
  $repoProperty.SetValue($second, $projectRepo)
  $projectTarget = $resolve.Invoke($second, @($set))
  Assert-ProfileTest ($projectTarget.HostPort -eq 2224) 'startup project overrides solution configuration'
  $rejected = $false
  try { $repoType.GetMethod('CredentialsFor', $instance).Invoke($projectRepo, @($projectTarget.Id, $set)) }
  catch { $rejected = $_.Exception.ToString().Contains('Create a local profile') }
  Assert-ProfileTest $rejected 'missing credential reference stops resolution'
  foreach ($invalid in @($json.Replace('"Development",', '"Undefined",').Replace('"name": "Undefined"', '"name": "Development"'),
    $json.Replace('2022', '65536'), $json.Replace('./app', '../outside'), $json.Replace('dev.example.test','host;invalid'),
    $json.Replace('"schemaVersion": 1', '"schemaVersion": 2'), '{')) {
    [IO.File]::WriteAllText($configPath, $invalid)
    $rejected = $false
    try { $discover.Invoke($null, $files) }
    catch { $rejected = $_.Exception.ToString().Contains('linuxdbg.config') }
    if (!$rejected) { throw "Invalid repository settings accepted: $invalid" }
  }
  Assert-ProfileTest $rejected 'invalid configuration blocks fallback to another file'
  foreach ($bad in 'userPass','userPrivateKeyPassword','userPrivateKeyPath','useSSHExeEnabled','id','hostIp') {
    [IO.File]::WriteAllText($configPath, $json.Replace('"name":', ('"' + $bad + '": "ignored", "name":')))
    $rejected = $false
    try { $discover.Invoke($null, $files) }
    catch { $rejected = $_.Exception.ToString().Contains('linuxdbg.config') }
    Assert-ProfileTest $rejected "rejected unsupported or duplicate field $bad"
  }
  $repoProperty.SetValue($repoSolution, $projectRepo)
  Assert-ProfileTest ($null -eq $resolve.Invoke($repoSolution, @($set))) 'missing saved repository ID blocks fallback'

  $dialog = $a.GetType('VsLinuxDebugger.Profiles.ArchiveDialog').GetConstructors($instance)[0].Invoke((,$profiles))
  Assert-ProfileTest ($dialog.FindName('IncludeKeys').IsChecked -and $dialog.FindName('IncludePasswords').IsChecked) 'export dialog defaults'
  $dialog.Close()
}
finally {
  foreach ($name in 'test.key','restored.key','profiles.dat','profiles.dat.lock','.git','linuxdbg.config',
    'src\linuxdbg.config','src\app\linuxdbg.config','src\app','src') {
    $path = Join-Path $root $name
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
  }
  Remove-Item -LiteralPath $root
}
