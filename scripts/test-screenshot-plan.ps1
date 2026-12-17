#requires -Version 7.0
param([string]$Cli = "$PSScriptRoot/../artifacts/seapower-cli/seapower-cli.exe")
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$ini = [IO.Path]::GetTempFileName()
try {
    $plan = @'
[General]
Name=Ignored
[ScreenshotDefaults]
Unit=usn_ddg_kidd
Pitch=10.5 // decimal degrees
Distance=240
Frame=16:9
[Screenshot.Bow]
Yaw=145
[Screenshot.Profile]
Variant=2
Frame=1:1
Yaw=90
ShowHud=true
[Models]
Mesh=Ignored
'@
    Set-Content -LiteralPath $ini -Value $plan
    $result = & $Cli bake-screenshots --ini $ini --format json | ConvertFrom-Json
    if ($LASTEXITCODE -or $result.state -ne 'validated' -or $result.count -ne 2 -or
        $result.views[0].name -cne 'Bow' -or $result.views[0].showHud -or
        $result.views[0].frame -ne '16:9' -or $result.views[1].frame -ne '1:1' -or
        $result.views[1].unit -ne 'usn_ddg_kidd' -or $result.views[1].pitch -ne 10.5 -or
        $result.views[1].variant -ne 2 -or !$result.views[1].showHud) { throw 'Incorrect screenshot plan' }

    foreach ($bad in @('Pitch=NaN','Distance=-5','SettleFrames=0','Fov=123','Varaint=1','Yaw=45',
                       '[Screenshot.bow]','[Screenshot../outside]','Unit=../other','ShowHud=maybe')) {
        Set-Content -LiteralPath $ini -Value ($plan.Replace('Yaw=90',"Yaw=90`n$bad"))
        $failure = & $Cli bake-screenshots --ini $ini --format json 2>&1 | Out-String
        if (!$LASTEXITCODE -or $failure -notmatch 'Line 1[34]') { throw "Invalid case $bad returned $failure" }
    }
    foreach ($bad in @('0:1','1:0','16x9','5:1','1:5','0:0')) {
        Set-Content -LiteralPath $ini -Value ($plan.Replace('Frame=1:1',"Frame=$bad"))
        $failure = & $Cli bake-screenshots --ini $ini --format json 2>&1 | Out-String
        if (!$LASTEXITCODE -or $failure -notmatch 'Use Frame') { throw "Invalid frame $bad returned $failure" }
    }
    Write-Output 'Offline plan validation passed.'
} finally {
    Remove-Item -LiteralPath $ini
}
