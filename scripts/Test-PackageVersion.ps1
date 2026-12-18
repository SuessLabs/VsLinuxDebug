param(
  [string]$PackagePath = "$PSScriptRoot\..\output\Release\VsLinuxDebugger.vsix",
  [string]$ExpectedVersion
)

$ErrorActionPreference = 'Stop'
if (!$ExpectedVersion) {
  [xml]$source = Get-Content -Raw "$PSScriptRoot\..\src\VsLinuxDebugger\source.extension.vsixmanifest"
  $ExpectedVersion = $source.PackageManifest.Metadata.Identity.Version
}

# Inspect the DLL shipped in the VSIX even if the build directory contains a newer copy.
$dll = [IO.Path]::GetTempFileName()
try {
  $package = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $PackagePath).Path)
  try {
    $manifest = [xml]::new()
    $manifest.Load($package.GetEntry('extension.vsixmanifest').Open())
    [IO.Compression.ZipFileExtensions]::ExtractToFile($package.GetEntry('VsLinuxDebugger.dll'), $dll, $true)
  } finally {
    $package.Dispose()
  }

  $versions = [ordered]@{
    VSIX = $manifest.PackageManifest.Metadata.Identity.Version
    AssemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($dll).Version.ToString()
    AssemblyFileVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($dll).FileVersion
  }
  foreach ($entry in $versions.GetEnumerator()) {
    Write-Host "$($entry.Key) $($entry.Value)"
    if ($entry.Value -ne $ExpectedVersion) {
      throw "Expected $($entry.Key) $ExpectedVersion, found $($entry.Value)"
    }
  }
} finally {
  Remove-Item -LiteralPath $dll
}
