# Only the new build, license and user guide belong in the archive.
$ErrorActionPreference='Stop'
$version='0.20.0-beta.3'
$root=Split-Path -Parent $PSScriptRoot
$dest=Join-Path $root 'dist'
$zip=Join-Path $dest "Foldspace-$version-windows.zip"
if(Test-Path -LiteralPath $zip){throw "Archive already exists: $zip"}

$bin=Join-Path ([IO.Path]::GetTempPath()) ('Foldspace-build-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $bin
& (Join-Path $PSScriptRoot 'build.ps1') -OutputDirectory $bin
Copy-Item -LiteralPath (Join-Path $root 'docs\使用说明.txt') -Destination $bin
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $bin
$null=New-Item -ItemType Directory -Path $dest -Force
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($bin,$zip)
Get-FileHash -LiteralPath $zip
