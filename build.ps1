param([string]$Out = "$PSScriptRoot\build", [switch]$Probe, [switch]$Test, [switch]$Hardware, [switch]$ControllerCheck)
$ErrorActionPreference = "Stop"
$Out = [IO.Path]::GetFullPath($Out)
New-Item -ItemType Directory -Path $Out -Force | Out-Null
Push-Location $PSScriptRoot
try {
$framework = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$kits = "\Windows Kits\10\UnionMetadata"
$programs = [Environment]::GetFolderPath("ProgramFilesX86")
$metadata = (Get-ChildItem "$programs$kits\10.*\Windows.winmd" | Sort-Object -Property FullName -Descending | Select-Object -First 1).FullName
$compiler = (Get-ChildItem "$programs\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe","$env:ProgramFiles\Microsoft Visual Studio\*\*\MSBuild\Current\Bin\Roslyn\csc.exe" -ErrorAction SilentlyContinue | Sort-Object -Property FullName -Descending | Select-Object -First 1).FullName
if (!$metadata -or !$compiler) { throw 'Requiere el SDK de Windows y Roslyn de Visual Studio Build Tools.' }
$refs = @("mscorlib","System","System.Core","System.Drawing","System.Windows.Forms","System.Xaml","System.Xml","System.Xml.Linq","System.Runtime","System.Runtime.WindowsRuntime","System.Runtime.InteropServices.WindowsRuntime","System.Threading.Tasks","System.Collections","System.ObjectModel","WPF\WindowsBase","WPF\PresentationCore","WPF\PresentationFramework") | ForEach-Object { "/r:$framework\$_.dll" }
$flags = @("/nologo","/noconfig","/nostdlib+","/langversion:latest","/optimize+","/platform:x64","/utf8output","/codepage:65001","/deterministic+","/r:$metadata") + $refs
function Build-VioBinary([string[]]$Options) {
    & $compiler @flags @Options
    if ($LASTEXITCODE) { throw "Error de compilacion" }
}
if ($ControllerCheck) {
    Build-VioBinary @("/out:$Out\ControllerCheck.exe","tests\Controller.cs","src\Native.cs","src\Battery.cs","src\ControllerModels.cs","src\Bluetooth.cs","src\Pairing.cs","src\Shared.cs")
    return
}
if ($Probe) {
    Build-VioBinary @("/out:$Out\Probe.exe","tests\Probe.cs","src\Native.cs","src\Battery.cs","src\ControllerModels.cs","src\Bluetooth.cs","src\Pairing.cs","src\Shared.cs","src\Preferences.cs")
    & "$Out\Probe.exe"
    return
}
$common = @("/target:winexe","/win32manifest:src\app.manifest","/win32icon:assets\VioLink.ico","/resource:assets\VioLink.ico,VioLink.ico","src\Shared.cs")
$assets = Get-ChildItem assets\*.png,src\*.xaml | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$appSources = @("src\Main.cs","src\Artwork.cs","src\Actions.cs","src\Bluetooth.cs","src\Pairing.cs","src\PairPanel.cs","src\Native.cs","src\Battery.cs","src\ControllerModels.cs","src\Preferences.cs")
if ($Test) {
    Build-VioBinary ($common + $assets + $appSources + @("/target:exe","/out:$Out\Checks.exe","/main:VioLink.Checks","/resource:installer\Setup.xaml,Setup.xaml","tests\Checks.cs"))
    & "$Out\Checks.exe"
    if ($LASTEXITCODE) {throw "Tests failed"}
    if ($Hardware) {
        & "$Out\Checks.exe" --hardware
        if ($LASTEXITCODE) {throw "Hardware checks failed"}
    }
    return
}
Build-VioBinary ($common + $assets + $appSources + @("/out:$Out\VioLink.exe"))
& "$PSScriptRoot\installer\Package.ps1" -Out $Out
Build-VioBinary ($common + @("/out:$Out\VioLink-Setup.exe","/resource:$Out\VioLink.msi,VioLink.msi","/resource:installer\Setup.xaml,Setup.xaml","installer\Setup.cs"))
Write-Host "VioLink -> $Out"
} finally { Pop-Location }



