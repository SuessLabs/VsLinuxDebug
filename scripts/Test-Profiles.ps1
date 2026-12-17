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
  if (!$success) { throw $description }
  Write-Output "Passed $description"
}
try {
  # Supply synthetic legacy values without opening the user's actual VS settings.
  $type = $a.GetType('Xeno.VsLinuxDebug.OptionsPages.OptionsPage', $true)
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
  $window = $manager.GetConstructors($instance)[0].Invoke(@($reload))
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
  $dialog = $a.GetType('VsLinuxDebugger.Profiles.ArchiveDialog').GetConstructors($instance)[0].Invoke((,$profiles))
  Assert-ProfileTest ($dialog.FindName('IncludeKeys').IsChecked -and $dialog.FindName('IncludePasswords').IsChecked) 'export dialog defaults'
  $dialog.Close()
}
finally {
  foreach ($name in 'test.key','restored.key','profiles.dat','profiles.dat.lock') {
    $path = Join-Path $root $name
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
  }
  Remove-Item -LiteralPath $root
}
