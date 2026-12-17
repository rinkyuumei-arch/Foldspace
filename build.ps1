$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /codepage:65001 /out:Foldspace.exe /r:"$fx\WPF\WindowsBase.dll" /r:"$fx\WPF\PresentationCore.dll" /r:"$fx\WPF\PresentationFramework.dll" /r:System.Windows.Forms.dll /r:System.Xaml.dll /r:System.Xml.Linq.dll /win32icon:Foldspace.ico Foldspace.cs Symbols.cs DesktopPreview.cs DesktopView.cs Snapshots.cs AutoSort.cs WindowsIntegration.cs Glaze.cs Orbit.cs Settings.cs Entries.cs Personalization.cs Health.cs Transfer.cs FirstRun.cs Welcome.cs Search.cs /resource:assets\Opening.mp4,Opening.mp4 /resource:assets\Still.png,Still.png
if($LASTEXITCODE){throw 'Build failed'}
