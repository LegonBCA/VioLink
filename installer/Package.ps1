param([Parameter(Mandatory=$true)][string]$Out,[switch]$Isolated)
$ErrorActionPreference="Stop"
$wix = Join-Path $Out "wix-3.14.1"
$zip = Join-Path $Out "wix-3.14.1.zip"
$hash = "15D50463C73DCE31FBEA5440AC33AF47E92D54D4188166D207E9E39577B8FE0F"
if (!(Test-Path $zip)) {
    Invoke-WebRequest -Uri "https://api.nuget.org/v3-flatcontainer/wix/3.14.1/wix.3.14.1.nupkg" -OutFile $zip -UseBasicParsing
}
if ((Get-FileHash -Path $zip -Algorithm SHA256).Hash -ne $hash) { throw "El paquete de WiX no coincide con SHA-256." }
if (!(Test-Path "$wix\tools\light.exe")) { Expand-Archive -Path $zip -DestinationPath $wix -Force }
$ver = [Diagnostics.FileVersionInfo]::GetVersionInfo("$Out\VioLink.exe")
$v = "$($ver.FileMajorPart).$($ver.FileMinorPart).$($ver.FileBuildPart)"
$defines = @("-dVersion=$v","-dOutput=$Out")
$name='VioLink'
if ($Isolated) {
    $name='VioLink-Test'
    $defines += @("-dIsolated=1","-dAppGuid=8DF24874-CD08-453E-8473-0BC9618FB07A","-dMenuGuid=09BBAE6B-A3D8-4F50-BF6E-EAFA732975FA","-dDeskGuid=6FACF1F7-7C38-4726-B838-38A469657272")
} else {
    $defines += @("-dAppGuid=BBF48962-C385-4537-AB17-77C31F0616E7","-dMenuGuid=8538C674-1BB0-45DE-AB70-6940D7B5BD6D","-dDeskGuid=7DCB421C-583A-4384-8672-B82A8AAA9E18")
}
& "$wix\tools\candle.exe" -nologo -arch x64 @defines -out "$Out\$name.wixobj" "installer\Product.wxs"
if ($LASTEXITCODE) {throw "candle.exe fallo"}
& "$wix\tools\light.exe" -nologo -sval -out "$Out\$name.msi" "$Out\$name.wixobj"
if ($LASTEXITCODE) {throw "light.exe fallo"}
