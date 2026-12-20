$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not (Test-Path -LiteralPath .env)) {
    $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
    $lines = foreach ($key in 'POSTGRES_PASSWORD','APP_PASSWORD') {
        $bytes = New-Object byte[] 32
        $generator.GetBytes($bytes)
        $key + '=' + [BitConverter]::ToString($bytes).Replace('-', '')
    }
    $generator.Dispose()
    $lines | Set-Content -LiteralPath .env -Encoding Ascii
}
docker compose up -d --build --wait
if ($LASTEXITCODE -ne 0) { throw 'See docker compose logs' }
$port = if ($env:WEB_PORT) { $env:WEB_PORT } else { '8086' }
Write-Host "http://localhost:$port"
