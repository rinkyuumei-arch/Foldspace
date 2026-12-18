param([string]$Executable = (Join-Path $PSScriptRoot '..\dist\app\Foldspace.exe'))
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Executable).Path
$temp=Join-Path ([IO.Path]::GetTempPath()) ('Foldspace-test-'+[guid]::NewGuid().ToString('N'))
Add-Type -AssemblyName PresentationFramework,System.Xml.Linq
[void][Reflection.Assembly]::LoadFrom($exe)
$base=New-Item -ItemType Directory -Path $temp
$desk=(New-Item -ItemType Directory -Path "$base\desktop").FullName
$db=[Snapshots]::new($desk,"$base\archive")
$icons=[System.Xml.Linq.XElement]::Parse("<icons manual='true'><icon path='$desk\a.pdf' x='4' y='25'/><icon path='$desk\b.png' x='50' y='60'/></icons>")
Set-Content "$desk\a.pdf" 'original'
Set-Content "$desk\b.png" 'image'
Set-Content "$desk\unknown.xyz" 'untouched'
$orig=(Get-FileHash "$desk\a.pdf").Hash
function PrepareBatch {
 $rows=[DesktopPreview]::Scan($desk,$desk) | Where-Object {[DesktopPreview]::Eligible($_)}
 $db.Prepare($rows,$icons)
}
function ExpectBlock($batch){
 $blocked=$false
 try {[void]$db.Transfer($batch,$true)}catch {$blocked=$true}
 if(!$blocked){throw 'expected conflict'}
}
$b=PrepareBatch
[void]$db.Transfer($b,$false)
if((Test-Path "$desk\a.pdf") -or !(Test-Path "$desk\unknown.xyz")){throw 'move'}
Set-Content "$desk\a.pdf" 'new'
ExpectBlock $b
if((Get-Content "$desk\a.pdf") -ne 'new' -or (Test-Path "$desk\b.png")){throw 'overwrite'}
Move-Item -LiteralPath "$desk\a.pdf" -Destination "$desk\new.txt"
$db=[Snapshots]::new($desk,"$base\archive")
if($db.Latest() -ne $b){throw 'restart'}
[void]$db.Transfer($b,$true)
if((Get-FileHash "$desk\a.pdf").Hash -ne $orig){throw 'hash'}
$bad=[System.Xml.Linq.XElement]::Parse('<icons/>')
if([Snapshots]::Matches($db.Positions($b),$bad)){throw 'coords'}
$db.Complete($b,$icons)
if($db.Latest()){throw 'history'}
$b=PrepareBatch
$group=(New-Item -ItemType Directory -Path "$b\文档").FullName
Move-Item -LiteralPath "$desk\a.pdf" -Destination $group
[void]$db.Transfer($b,$true)
$db.Complete($b,$icons)
$b=PrepareBatch
[void]$db.Transfer($b,$false)
Set-Content "$b\文档\a.pdf" 'changed'
ExpectBlock $b
'PASS roundtrip, coordinates (simulated), conflict, restart, partial, modified, unknown'
