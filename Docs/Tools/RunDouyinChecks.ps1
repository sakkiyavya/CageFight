#requires -Version 7.2
# Use Unity's C# compiler and Mono so these tests never need an account, device or live ads.
param([Parameter(Mandatory)][string]$UnityEditor)
$ErrorActionPreference = 'Stop'
$data = Join-Path (Split-Path -Parent (Resolve-Path -LiteralPath $UnityEditor).Path) 'Data'
$runtime = Join-Path $PSScriptRoot '../../Assets/Runtime/TTSDK'
$output = Join-Path $PSScriptRoot '../../Library/DouyinChecks'
$mono = Join-Path $data 'MonoBleedingEdge'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$references = foreach ($dll in 'mscorlib', 'System', 'System.Core') {
    "-r:$mono/lib/mono/4.5/$dll.dll"
}
foreach ($test in 'SidebarRevisit', 'RewardedVideo', 'BattleRecorder', 'BookOpening') {
    $source = switch ($test) {
        'BookOpening' { '../UISystem/FairyGuiBookArt' }
        'RewardedVideo' { 'DouyinRewardedVideoAd' }
        default { "Douyin$test" }
    }
    $executable = Join-Path $output "${test}Check.exe"
    & "$data/NetCoreRuntime/dotnet.exe" "$data/DotNetSdkRoslyn/csc.dll" -nologo -target:exe -langversion:9.0 `
        -define:UNITY_WEBGL -nostdlib @references "-out:$executable" "$PSScriptRoot/${test}Check.cs" "$runtime/$source.cs"
    if ($LASTEXITCODE -ne 0) { throw "$test compilation failed" }
    & "$mono/bin/mono.exe" $executable
    if ($LASTEXITCODE -ne 0) { throw "$test test failed" }
}
& "$PSScriptRoot/DailyGiftCheck.ps1"
