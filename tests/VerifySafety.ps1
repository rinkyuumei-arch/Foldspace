param([string]$Executable = (Join-Path $PSScriptRoot '..\dist\app\Foldspace.exe'))
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Executable).Path
$temp=Join-Path ([IO.Path]::GetTempPath()) ('Foldspace-test-'+[guid]::NewGuid().ToString('N'))
Add-Type -AssemblyName PresentationFramework,System.Xml.Linq
$asm=[Reflection.Assembly]::LoadFrom($exe)
$base=(New-Item -ItemType Directory -Path $temp).FullName
function ExpectFailure($action,$label){
    try{& $action}catch{
        if($_.Exception.GetBaseException() -is [System.IO.IOException]){return}
        if($_.Exception.GetBaseException() -is [System.Xml.XmlException]){return}
        if($_.Exception.GetBaseException() -is [System.IO.InvalidDataException]){return}
        throw
    }
    throw "Expected block: $label"
}
$first=$asm.GetType('FirstRun')
$ensure=$first.GetMethod('Ensure')
$file="$base\layout.xml"
$valid='<layout theme="glaze"><group name="AI"><item name="Demo" target="demo"/></group></layout>'
Set-Content "$file.bak" $valid -Encoding utf8
Set-Content $file '<layout>' -Encoding utf8
$badHash=(Get-FileHash $file).Hash
[void]$ensure.Invoke($null,@($file))
$kept=Get-ChildItem $base -Filter '*.damaged-*'
if((Get-FileHash $kept.FullName).Hash -ne $badHash -or ([xml](Get-Content $file -Raw)).layout.group.item.name -ne 'Demo'){throw 'backup recovery'}
$first.GetMethod('Save').Invoke($null,@($file,[System.Xml.Linq.XElement]::Parse('<layout theme="mist"/>')))
if(([xml](Get-Content "$file.bak" -Raw)).layout.theme -ne 'glaze'){throw 'backup rotation'}
$savedHash=(Get-FileHash $file).Hash
$locked=[IO.File]::Open($file,'Open','Read','Read')
try{
    ExpectFailure {$first.GetMethod('Save').Invoke($null,@($file,[System.Xml.Linq.XElement]::Parse('<layout theme="ivory"/>')))} 'locked layout'
}finally{$locked.Dispose()}
if((Get-FileHash $file).Hash -ne $savedHash -or (Get-ChildItem $base -Filter 'layout.xml.*.tmp')){throw 'failed save changed layout or left personal data'}
Set-Content $file '<layout><group/></layout>'
Set-Content "$file.bak" '<broken>'
$before=(Get-FileHash $file).Hash
ExpectFailure {$ensure.Invoke($null,@($file))} 'two broken layouts'
if($before -ne (Get-FileHash $file).Hash){throw 'damaged layout replaced'}
$desk=(New-Item -ItemType Directory -Path "$base\desktop").FullName
$db=[Snapshots]::new($desk,"$base\archive")
$icons=[System.Xml.Linq.XElement]::Parse("<icons manual='true'><icon path='$desk\a.pdf' x='4' y='25'/><icon path='$desk\b.png' x='50' y='60'/></icons>")
Set-Content "$desk\a.pdf" 'a'
Set-Content "$desk\b.png" 'b'
$rows=[DesktopPreview]::Scan($desk,$desk).ToArray()
Add-Content "$desk\a.pdf" 'changed'
ExpectFailure {$db.Prepare($rows,$icons)} 'stale selection'
$rows=[DesktopPreview]::Scan($desk,$desk).ToArray()
$b=$db.Prepare($rows,$icons)
if($db.Latest()){throw 'unstarted plan hid history'}
New-Item -ItemType File -Path "$b\moving" | Out-Null
$group=New-Item -ItemType Directory -Path "$b\文档"
Move-Item -LiteralPath "$desk\a.pdf" -Destination $group.FullName
$db=[Snapshots]::new($desk,"$base\archive")
if($db.Latest() -ne $b){throw 'lost pending batch'}
ExpectFailure {$db.Prepare($rows,$icons)} 'unfinished batch'
[void]$db.Transfer($b,$true)
$one=$db.Positions($b)
if(@($one.Elements()).Count -ne 1 -or $one.Element('icon').Attribute('path').Value -ne "$desk\a.pdf"){throw 'wrong icon subset'}
[void]$db.Transfer($b,$true)
if(![System.Xml.Linq.XNode]::DeepEquals($db.Positions($b),$one)){throw 'retry'}
$db.Complete($b,$one)
ExpectFailure {$db.Transfer($b,$false)} 'replayed batch'
$rows=[DesktopPreview]::Scan($desk,$desk).ToArray()
$b=$db.Prepare($rows,$icons)
[void]$db.Transfer($b,$false)
[void]$db.Transfer($b,$true)
Add-Content "$desk\b.png" 'edited again'
ExpectFailure {$db.Complete($b,$icons)} 'edited before completion'
if(Test-Path "$b\restored"){throw 'incorrect completion'}
$db=[Snapshots]::new($desk,"$base\journal-check")
Set-Content "$desk\b.png" 'fresh sample'
$b=$db.Prepare([DesktopPreview]::Scan($desk,$desk).ToArray(),$icons)
[void]$db.Transfer($b,$false)
[void]$db.Transfer($b,$true)
$journal=Join-Path $b 'restoring'
$originalJournal=[IO.File]::ReadAllBytes($journal)
Set-Content -LiteralPath $journal -Value '<icons/>'
ExpectFailure {$db.Complete($b,[System.Xml.Linq.XElement]::Parse('<icons/>'))} 'blank position journal'
if(Test-Path "$b\restored"){throw 'false completion after blank record'}
[IO.File]::WriteAllBytes($journal,$originalJournal)
$db.Complete($b,$icons)
# Simulate an interrupted restore written before the journal count existed.
$db=[Snapshots]::new($desk,"$base\legacy-check")
$b=$db.Prepare([DesktopPreview]::Scan($desk,$desk).ToArray(),$icons)
[void]$db.Transfer($b,$false)
[void]$db.Transfer($b,$true)
foreach($record in 'snapshot.xml','restoring'){
    $legacy=[System.Xml.Linq.XElement]::Load("$b\$record")
    $legacy.SetAttributeValue('journal',$null)
    $legacy.SetAttributeValue('count',$null)
    $legacy.Save("$b\$record")
}
[void]$db.Transfer($b,$true)
$db.Complete($b,$icons)
'PASS backup recovery, locked save, validation, stale preview, pending guard, selective positions, retry, replay, journal integrity, legacy restore'
