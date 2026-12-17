$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,System.Xml.Linq
$asm=[Reflection.Assembly]::LoadFrom((Join-Path $pwd.Path 'Foldspace.exe'))
$base=(New-Item -ItemType Directory -Name ([guid]::NewGuid())).FullName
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
'PASS backup recovery, validation, stale preview, pending guard, selective positions, retry, replay, final content verification'
