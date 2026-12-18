# Only use with a trusted local build. This test executes the packaged binary.
param([Parameter(Mandatory=$true)][string]$Archive)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$path=(Resolve-Path -LiteralPath $Archive).Path
$zip=[IO.Compression.ZipFile]::OpenRead($path)
try {
    $expected='Foldspace.exe','LICENSE','使用说明.txt'
    if($zip.Entries.Count -ne $expected.Count -or
       (Compare-Object $expected @($zip.Entries.FullName) -CaseSensitive)){
        throw 'Unexpected package contents'
    }
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('Foldspace-review-'+[guid]::NewGuid().ToString('N'))
    $null=New-Item -ItemType Directory -Path $dir
    foreach($entry in $zip.Entries){
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $dir $entry.FullName))
    }
}finally{$zip.Dispose()}
Write-Output "Isolated test directory: $dir"
$legacy=Join-Path $dir 'layout.xml'
Set-Content -LiteralPath $legacy -Value '<invalid/>' -Encoding UTF8
$before=(Get-FileHash -LiteralPath $legacy).Hash
$p=Start-Process -FilePath (Join-Path $dir 'Foldspace.exe') -WorkingDirectory $dir -ArgumentList '--test' -WindowStyle Hidden -PassThru
if(!$p.WaitForExit(90000)){throw 'Package test timed out'}
if($p.ExitCode -ne 0){throw "Package test failed ($($p.ExitCode)). Check $dir\test.log"}
if(!(Test-Path -LiteralPath "$dir\test.local\Foldspace\layout.xml") -or
   (Get-FileHash -LiteralPath $legacy).Hash -ne $before){throw 'Test layout isolation failed'}
if(!(Select-String -LiteralPath "$dir\test.log" -SimpleMatch 'Glide OK' -Quiet)){throw 'UI test did not complete'}
if(!(Select-String -LiteralPath "$dir\transfer.log" -SimpleMatch 'PASS' -Quiet)){throw 'Migration test did not complete'}
Get-Content -LiteralPath "$dir\search.log"
$p=Start-Process -FilePath (Join-Path $dir 'Foldspace.exe') -WorkingDirectory $dir -ArgumentList '--test --opening' -WindowStyle Hidden -PassThru
if(!$p.WaitForExit(45000)){throw 'Opening test timed out'}
if($p.ExitCode -ne 0 -or !(Select-String -LiteralPath "$dir\opening.log" -SimpleMatch 'Replay skipped, About restored' -Quiet)){
    throw "Opening test failed. Check $dir\opening.log"
}
if((Get-FileHash -LiteralPath $legacy).Hash -ne $before){throw 'Opening test touched legacy layout'}
Write-Output 'PASS package contents, standalone UI, migration, welcome, replay and legacy layout isolation'

# Each .NET Framework assembly is loaded in a fresh process so no stale build is reused.
foreach($test in 'VerifyFirstRun.ps1','Verify.ps1','VerifyAuto.ps1','VerifySafety.ps1','VerifyEvents.ps1'){
    & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File (Join-Path $PSScriptRoot $test) -Executable (Join-Path $dir 'Foldspace.exe')
    if($LASTEXITCODE){throw "Failed: $test"}
}
