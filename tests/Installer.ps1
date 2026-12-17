param([string]$Out="$PSScriptRoot\..\build")
$ErrorActionPreference="Stop"
$Out=[IO.Path]::GetFullPath($Out)
if (!(Test-Path "$Out\VioLink.exe")) {throw "Primero ejecuta build.ps1"}
if(Test-Path "HKCU:\Software\VioLink_Package_Test") {throw 'Existe una prueba anterior. No se modificara esa instalacion.'}
$target=Join-Path $Out ("isolated-"+[Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $target | Out-Null
$msi="$Out\VioLink-Test.msi"
Push-Location "$PSScriptRoot\.."
try {
    & ".\installer\Package.ps1" -Out $Out -Isolated
    $params='/i "{0}" /qn /norestart INSTALLDIR="{1}\app" TESTMENU="{1}\menu" TESTDESK="{1}\desk" TESTSTARTUP="{1}\startup" CREATE_DESKTOP=1 /l*v "{1}\install.log"' -f $msi,$target
    $process=Start-Process -FilePath "$env:windir\System32\msiexec.exe" -ArgumentList $params -Wait -PassThru -WindowStyle Hidden
    if($process.ExitCode -ne 0) {throw "MSI install failed $($process.ExitCode) $target"}
    try {
        if((Get-FileHash "$target\app\VioLink.exe").Hash -ne (Get-FileHash "$Out\VioLink.exe").Hash) {throw 'Hash incorrecto'}
        foreach($short in @("menu","desk")) {
            $link=Join-Path $target "$short\VioLink_Package_Test.lnk"
            if(!(Test-Path -LiteralPath $link)) {throw "Falta $short"}
            $s=New-Object -ComObject WScript.Shell
            if ($s.CreateShortcut($link).TargetPath -ne "$target\app\VioLink.exe") {throw "Destino incorrecto"}
        }
        Write-Host "PASS installer / binary integrity / shortcuts"
    } finally {
        $params='/x "{0}" /qn /norestart INSTALLDIR="{1}\app" TESTMENU="{1}\menu" TESTDESK="{1}\desk" TESTSTARTUP="{1}\startup" /l*v "{1}\uninstall.log"' -f $msi,$target
        $process=Start-Process -FilePath "$env:windir\System32\msiexec.exe" -ArgumentList $params -Wait -PassThru -WindowStyle Hidden
        if ($process.ExitCode -ne 0) {throw "MSI uninstall failed $($process.ExitCode)"}
    }
    if ((Test-Path "$target\app\VioLink.exe") -or (Test-Path "$target\*\*.lnk") -or (Test-Path "HKCU:\Software\VioLink_Package_Test")) {throw 'Uninstall left test data'}
    Write-Host "PASS uninstall / shortcut and registry cleanup"
} finally {Pop-Location}

