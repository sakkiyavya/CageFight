param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('ping', 'scene.status', 'scene.open')]
    [string]$Action,
    [string]$Scene,
    [string]$ProjectPath = (Split-Path -Parent $PSScriptRoot),
    [ValidateRange(1, 600)]
    [int]$TimeoutSeconds = 30
)

$ErrorActionPreference = 'Stop'
$project = [IO.Path]::GetFullPath($ProjectPath)
if (-not (Test-Path -LiteralPath (Join-Path $project 'Assets') -PathType Container)) {
    throw "Unity project not found: $project"
}
if ($Action -eq 'scene.open' -and [string]::IsNullOrWhiteSpace($Scene)) {
    throw 'Use -Scene Assets/Scenes/Startup.unity with scene.open.'
}

$directory = Join-Path $project 'Temp/CageFightEditorBridge'
$requestPath = Join-Path $directory 'request.json'
[IO.Directory]::CreateDirectory($directory) | Out-Null
if (Test-Path -LiteralPath $requestPath) {
    throw "Another request is pending: $requestPath"
}

$id = [Guid]::NewGuid().ToString('D')
$responsePath = Join-Path $directory "$id.response.json"
$temporaryPath = Join-Path $directory "$id.request.tmp"
$request = @{ id = $id; command = $Action; path = $Scene } | ConvertTo-Json -Compress
[IO.File]::WriteAllText($temporaryPath, $request, [Text.UTF8Encoding]::new($false))
[IO.File]::Move($temporaryPath, $requestPath)

$deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
while ([DateTime]::UtcNow -lt $deadline) {
    if (Test-Path -LiteralPath $responsePath) {
        $response = Get-Content -LiteralPath $responsePath -Raw -Encoding UTF8 | ConvertFrom-Json
        Remove-Item -LiteralPath $responsePath
        $response | ConvertTo-Json -Depth 5
        if (-not $response.success) { exit 1 }
        exit 0
    }
    Start-Sleep -Milliseconds 200
}

# A timed-out request must not execute unexpectedly after this process exits.
if (Test-Path -LiteralPath $requestPath) {
    $pending = Get-Content -LiteralPath $requestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($pending.id -eq $id) { Remove-Item -LiteralPath $requestPath }
}
throw "Unity Editor did not answer within $TimeoutSeconds seconds. Check that this project is open and compilation has finished."
