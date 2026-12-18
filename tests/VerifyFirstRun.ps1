param([string]$Executable = (Join-Path $PSScriptRoot '..\dist\app\Foldspace.exe'))
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Executable).Path
$temp=Join-Path ([IO.Path]::GetTempPath()) ('Foldspace-test-'+[guid]::NewGuid().ToString('N'))
Add-Type -AssemblyName System.Xml.Linq
$type=[Reflection.Assembly]::LoadFrom($exe).GetType('FirstRun')
$resolve=$type.GetMethod('Resolve')
$ensure=$type.GetMethod('Ensure')
$create=$type.GetMethod('Create',[Reflection.BindingFlags]'NonPublic,Static')
$base=(New-Item -ItemType Directory -Path $temp).FullName
$a=$resolve.Invoke($null,@($base,"$base\A"))
$b=$resolve.Invoke($null,@($base,"$base\B"))
$intro=$type.Assembly.GetType('Foldspace').GetMethod('NeedsWelcome',[Reflection.BindingFlags]'NonPublic,Static')
if(!$intro.Invoke($null,@($a,$false,$false)) -or $intro.Invoke($null,@($a,$true,$false)) -or
   $intro.Invoke($null,@($a,$false,$true))){throw 'welcome gate'}
$ensure.Invoke($null,@($a))
if($intro.Invoke($null,@($a,$false,$false))){throw 'repeated welcome'}
if($a -eq $b -or !$a.StartsWith("$base\A\") -or !$b.StartsWith("$base\B\")){throw 'account isolation'}
$apps=New-Object 'System.Collections.Generic.Dictionary[string,string]'
$empty=$create.Invoke($null,@($apps.psobject.BaseObject))
if(@($empty.Elements()).Count -ne 5 -or @($empty.Descendants('item')).Count -ne 0){throw 'empty'}
$apps.Add('Steam','example')
$apps.Add('ChatGPT','example')
$apps.Add('Unknown','other')
$demo=$create.Invoke($null,@($apps.psobject.BaseObject))
if(@($demo.Descendants('item')).Count -ne 1){throw 'duplicate or unknown'}
$backup=Join-Path $base 'layout.xml.bak'
Set-Content $backup 'backup'
$legacy=$resolve.Invoke($null,@($base,"$base\A"))
if($intro.Invoke($null,@($legacy,$false,$false))){throw 'welcome during recovery'}
$blocked=$false
try{$ensure.Invoke($null,@($legacy))}catch{$blocked=$true}
if(!$blocked -or (Test-Path $legacy)){throw 'orphaned backup'}
Set-Content $legacy '<layout theme="ivory"/>'
$hash=(Get-FileHash $legacy).Hash
$ensure.Invoke($null,@($legacy))
if((Get-FileHash $legacy).Hash -ne $hash){throw 'overwritten'}
'PASS profiles, no apps, duplicates, unknown, backup guard, existing layout'
