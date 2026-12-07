$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$destination = Join-Path $projectRoot 'dist/EkranKayit-win-x64'
dotnet publish (Join-Path $projectRoot 'src/EkranKayit.csproj') -c Release -r win-x64 --self-contained true -p:DebugType=None -p:DebugSymbols=false -o $destination
if ($LASTEXITCODE -ne 0) { throw 'Portable build failed.' }
Copy-Item -LiteralPath (Join-Path $projectRoot 'LICENSE') -Destination $destination
Copy-Item -LiteralPath (Join-Path $projectRoot 'THIRD-PARTY-NOTICES.md') -Destination $destination
Write-Host "Portable app: $destination"
Write-Host 'Add ffmpeg.exe beside EkranKayit.exe or make FFmpeg available on PATH.'
