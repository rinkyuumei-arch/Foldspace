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
$layout="$base\layout.xml"
Set-Content $layout "<layout><item name='pin' target='$desk\pin.pdf'/></layout>" -Encoding utf8
$r=[WatchRules]::new(2,'pdf .PNG','skip.pdf')
$q=[ArrivalQueue]::new()
$t=[datetime]::UtcNow
function CheckDue([int]$sec,[int]$n){
 $set=$q.Due($desk,$t.AddSeconds($sec),$layout)
 if($set.Count -ne $n){throw "unexpected at $sec : $($set.Keys)"}
 return $set
}
Set-Content "$desk\old.pdf" 'old'
$null=CheckDue 0 0
foreach($name in 'pin.pdf','skip.pdf','x.exe','unknown.txt','a.pdf','b.png'){Set-Content "$desk\$name" 'sample';$q.Notice($desk,$r,$name,'Created',$t.AddSeconds(5))}
$lock=[IO.File]::Open("$desk\b.png",'Open','ReadWrite','None')
try{
 $null=CheckDue 5 0
 Add-Content "$desk\a.pdf" 'write'
 $q.Notice($desk,$r,'a.pdf','Changed',$t.AddSeconds(30))
 $null=CheckDue 30 0
 $null=CheckDue 36 0
 $ready=CheckDue 60 1
 if(!$ready.ContainsKey('a.pdf')){throw 'wrong candidate'}
 if([AutoSort]::Archive($desk,$layout,$ready,$icons,$db) -ne 1){throw 'archive'}
}finally{$lock.Dispose()}
if(Test-Path "$desk\a.pdf"){throw 'not moved'}
$batch=$db.Latest()
[void]$db.Transfer($batch,$true)
$db.Complete($batch,$icons)
$q=[ArrivalQueue]::new()
$null=CheckDue 70 0
$null=CheckDue 110 0
if((Get-ChildItem $desk).Count -ne 7){throw 'restore'}
$blocked=$false
try{[void][WatchRules]::new(2,'exe','')}catch{$blocked=$true}
if(!$blocked){throw 'unsafe type'}
Set-Content $layout "<layout><group name='Demo'><item name='pin' target='$desk/./pin.pdf'/></group></layout>" -Encoding utf8
$q.Notice($desk,$r,'pin.pdf','Created',$t)
$null=CheckDue 31 0
'PASS baseline, exclusions, pinned, locked, stability, archive, restore, no loop, whitelist'
