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
[Screenshot.Bow]
Yaw=145
[Screenshot.Profile]
Variant=2
Yaw=90
ShowHud=true
[Models]
Mesh=Ignored
'@
    Set-Content -LiteralPath $ini -Value $plan
    $result = & $Cli bake-screenshots --ini $ini --format json | ConvertFrom-Json
    if ($LASTEXITCODE -or $result.state -ne 'validated' -or $result.count -ne 2 -or
        $result.views[0].name -cne 'Bow' -or $result.views[0].showHud -or
        $result.views[1].unit -ne 'usn_ddg_kidd' -or $result.views[1].pitch -ne 10.5 -or
        $result.views[1].variant -ne 2 -or !$result.views[1].showHud) { throw 'Incorrect screenshot plan' }

    foreach ($bad in @('Pitch=NaN','Distance=-5','SettleFrames=0','Fov=123','Varaint=1','Yaw=45',
                       '[Screenshot.bow]','[Screenshot../outside]','Unit=../other','ShowHud=maybe')) {
        Set-Content -LiteralPath $ini -Value ($plan.Replace('Yaw=90',"Yaw=90`n$bad"))
        $failure = & $Cli bake-screenshots --ini $ini --format json 2>&1 | Out-String
        if (!$LASTEXITCODE -or $failure -notmatch 'Line 1[12]') { throw "Invalid case $bad returned $failure" }
    }
    Write-Output 'Offline plan validation passed.'
} finally {
    Remove-Item -LiteralPath $ini
}
