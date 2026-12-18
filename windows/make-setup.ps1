$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$release = Join-Path $root 'release\HappM3.exe'
$project = Join-Path $root 'HappM3.Setup\HappM3.Setup.csproj'
$payloadDir = Join-Path $root 'HappM3.Setup\payload'
$payload = Join-Path $payloadDir 'HappM3.exe.gz'
$output = Join-Path $root 'setup'

if (-not (Test-Path -LiteralPath $release)) {
    throw "Не найден $release. Сначала соберите HappM3 (dotnet publish ... -o release)."
}

New-Item -ItemType Directory -Force -Path $payloadDir | Out-Null
$input = [System.IO.File]::OpenRead($release)
try {
    $outputStream = [System.IO.File]::Create($payload)
    try {
        $gzip = New-Object System.IO.Compression.GZipStream($outputStream, [System.IO.Compression.CompressionLevel]::Optimal)
        try { $input.CopyTo($gzip) } finally { $gzip.Dispose() }
    } finally { $outputStream.Dispose() }
} finally { $input.Dispose() }

if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output -Recurse -Force }

dotnet publish $project -c Release -o $output -v q --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish завершился с кодом $LASTEXITCODE" }

$setupExe = Join-Path $output 'HappM3-Setup.exe'
if (-not (Test-Path -LiteralPath $setupExe)) { throw "Установщик не найден: $setupExe" }
$info = Get-Item -LiteralPath $setupExe
"OK: $setupExe ($([math]::Round($info.Length / 1MB, 1)) MB)"
"SHA256: $((Get-FileHash -LiteralPath $setupExe -Algorithm SHA256).Hash)"
