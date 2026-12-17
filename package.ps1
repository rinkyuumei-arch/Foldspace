# Build from an explicit source list. Never archive the working tree.
$ErrorActionPreference='Stop'
$version='0.18.3-local'
$source=$PSScriptRoot
$stage=Join-Path ([IO.Path]::GetTempPath()) ("Foldspace-build-"+[guid]::NewGuid().ToString('N'))
$bin=Join-Path $stage 'app'
$null=New-Item -ItemType Directory -Path $bin
foreach($name in 'build.ps1','Foldspace.ico','Foldspace.cs','Symbols.cs','DesktopPreview.cs','DesktopView.cs','Snapshots.cs','AutoSort.cs','WindowsIntegration.cs','Glaze.cs','Orbit.cs','Settings.cs','Entries.cs','Personalization.cs','Health.cs','Transfer.cs','FirstRun.cs','Welcome.cs','Search.cs'){
    Copy-Item -LiteralPath (Join-Path $source $name) -Destination $stage
}
$media=New-Item -ItemType Directory -Path (Join-Path $stage 'assets')
foreach($name in 'Opening.mp4','Still.png'){
    Copy-Item -LiteralPath (Join-Path $source "assets\$name") -Destination $media.FullName
}
Push-Location $stage
try {
    & (Join-Path $stage 'build.ps1')
    Copy-Item -LiteralPath (Join-Path $stage 'Foldspace.exe') -Destination $bin
    Copy-Item -LiteralPath (Join-Path $source '使用说明.txt') -Destination $bin
    Copy-Item -LiteralPath (Join-Path $source 'LICENSE') -Destination $bin
    $dest=Join-Path $source 'dist'
    if(!(Test-Path -LiteralPath $dest)){$null=New-Item -ItemType Directory -Path $dest}
    $zip=Join-Path $dest "Foldspace-$version-windows.zip"
    if(Test-Path -LiteralPath $zip){throw "Archive already exists: $zip"}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($bin,$zip)
    Get-FileHash -LiteralPath $zip
}finally{Pop-Location}
