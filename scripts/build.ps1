param([string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist\app'))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$sources=@(
    'src\Foldspace.cs'
    'src\Core\Diagnostics.cs'
    'src\Core\FirstRun.cs'
    'src\Core\Transfer.cs'
    'src\Core\WindowsIntegration.cs'
    'src\Desktop\AutoSort.cs'
    'src\Desktop\DesktopPreview.cs'
    'src\Desktop\DesktopView.cs'
    'src\Desktop\Snapshots.cs'
    'src\Interface\Glaze.cs'
    'src\Interface\Orbit.cs'
    'src\Interface\Search.cs'
    'src\Interface\Symbols.cs'
    'src\Interface\Welcome.cs'
    'src\Settings\Entries.cs'
    'src\Settings\Health.cs'
    'src\Settings\Personalization.cs'
    'src\Settings\Settings.cs'
    'src\Settings\Status.cs'
)
$references=@(
    "/r:$fx\WPF\WindowsBase.dll"
    "/r:$fx\WPF\PresentationCore.dll"
    "/r:$fx\WPF\PresentationFramework.dll"
    '/r:System.Windows.Forms.dll'
    '/r:System.Xaml.dll'
    '/r:System.Xml.Linq.dll'
)
$resources=@(
    '/win32icon:assets\Foldspace.ico'
    '/resource:assets\Opening.mp4,Opening.mp4'
    '/resource:assets\Still.png,Still.png'
)
$null=New-Item -ItemType Directory -Path $OutputDirectory -Force
$exe=Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path 'Foldspace.exe'
Push-Location -LiteralPath $root
try {
    & "$fx\csc.exe" /nologo /target:winexe /codepage:65001 "/out:$exe" @references @resources @sources
    if($LASTEXITCODE){throw 'Build failed'}
}finally{Pop-Location}
