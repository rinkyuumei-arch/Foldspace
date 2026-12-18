param([string]$Executable = (Join-Path $PSScriptRoot '..\dist\app\Foldspace.exe'))
$ErrorActionPreference='Stop'
$exe=(Resolve-Path -LiteralPath $Executable).Path
$temp=Join-Path ([IO.Path]::GetTempPath()) ('Foldspace-test-'+[guid]::NewGuid().ToString('N'))
Add-Type -AssemblyName PresentationFramework,System.Xml.Linq
[void][Reflection.Assembly]::LoadFrom($exe)
$dir=(New-Item -ItemType Directory -Path $temp).FullName
$layout="$dir\layout.xml"
Set-Content $layout '<layout/>'
Set-Content "$dir\old.pdf" 'old'
Set-Content "$dir\keep.pdf" 'before monitoring'
Set-Content "$dir\draft.pdf" 'old version'
$r=[WatchRules]::new(2,'pdf','skip.pdf')
$frame=New-Object Windows.Threading.DispatcherFrame
$clock=[Diagnostics.Stopwatch]::StartNew()
$script:result='timeout'
$watch=[DesktopEvents]::new($dir,$layout,$r,{
 param($ready)
 $script:result="$($ready.Keys) $($ready.Count)"
 $frame.Continue=$false
 return [Threading.Tasks.Task]::FromResult(0)
},{param($ex) $script:result=$ex.Message;$frame.Continue=$false})
try{
 Add-Content "$dir\old.pdf" 'edit'
 Rename-Item -LiteralPath "$dir\keep.pdf" -NewName 'renamed.pdf'
 Rename-Item -LiteralPath "$dir\draft.pdf" -NewName 'draft.old'
 Set-Content "$dir\draft.tmp" 'editor replacement'
 Rename-Item -LiteralPath "$dir\draft.tmp" -NewName 'draft.pdf'
 Set-Content "$dir\skip.pdf" 'skip'
 Set-Content "$dir\new.tmp" 'new'
 Rename-Item "$dir\new.tmp" 'new.pdf'
 Set-Content "$dir\gone.pdf" 'gone'
 Rename-Item "$dir\gone.pdf" 'gone.tmp'
 $t=New-Object Windows.Threading.DispatcherTimer
 $t.Interval=[TimeSpan]::FromSeconds(3)
 $t.Add_Tick({$t.Stop();Add-Content "$dir\new.pdf" 'more'})
 $t.Start()
 $timeout=New-Object Windows.Threading.DispatcherTimer
 $timeout.Interval=[TimeSpan]::FromSeconds(43)
 $timeout.Add_Tick({$timeout.Stop();$frame.Continue=$false})
 $timeout.Start()
 [Windows.Threading.Dispatcher]::PushFrame($frame)
 "$script:result at $($clock.Elapsed.TotalSeconds)s"
 if($script:result -ne 'new.pdf 1' -or $clock.Elapsed.TotalSeconds -lt 33){throw 'watch test failed'}
}finally{$watch.Dispose()}
