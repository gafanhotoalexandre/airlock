param(
    [string] $Destination = (Join-Path ([IO.Path]::GetTempPath()) "airlock-e04-$([Guid]::NewGuid().ToString('N'))"),
    [ValidateSet('Vite', 'Additional', 'All')] [string] $ScenarioSet = 'Vite'
)

$ErrorActionPreference = 'Stop'
$Destination = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $Destination) {
    throw "Use um diretório de destino novo: $Destination"
}

function Add-ViteFixture([string] $Directory, [string] $PackageName) {
    $null = [IO.Directory]::CreateDirectory($Directory)
    @{ name = $PackageName; private = $true } | ConvertTo-Json -Compress |
        Set-Content -Encoding utf8 -LiteralPath (Join-Path $Directory 'package.json')
    "<!doctype html><title>$PackageName</title><p>$PackageName</p>" |
        Set-Content -Encoding utf8 -LiteralPath (Join-Path $Directory 'index.html')
}

if ($ScenarioSet -ne 'Additional') {
    foreach ($name in 'site-a', 'site-b') {
        $directory = Join-Path $Destination $name
        Add-ViteFixture $directory $name
        Copy-Item "$PSScriptRoot/fixtures/vite/package*.json" -Destination $directory
        Push-Location -LiteralPath $directory
        try {
            & npm.cmd ci --no-audit --no-fund | Out-Host
            if ($LASTEXITCODE) { throw "Falha ao instalar Vite em $directory." }
            & npm.cmd pkg set "name=$name"
            if ($LASTEXITCODE) { throw "Falha ao nomear a amostra." }
            'export default {}' | Set-Content -Encoding utf8 vite.config.mjs
        } finally { Pop-Location }
    }
    Add-ViteFixture (Join-Path $Destination 'fixtures/site-a') 'site-a'
    Add-ViteFixture (Join-Path $Destination 'fixtures/site-b') 'site-b'
    Add-ViteFixture (Join-Path $Destination 'fixtures/conflict/launch') 'site-a'
    Add-ViteFixture (Join-Path $Destination 'fixtures/conflict/served') 'site-b'

    @'
import { fileURLToPath } from 'node:url';

export default { root: fileURLToPath(new URL('../served/', import.meta.url)) };
'@ | Set-Content -Encoding utf8 -LiteralPath (Join-Path $Destination 'fixtures/conflict/launch/vite.config.mjs')

    @'
const http = require('node:http');
const { createInterface } = require('node:readline');
const listener = http.createServer((_request, response) => response.end('Node genérico'))
    .listen(Number(process.argv[2]), '127.0.0.1', () => console.log('Node genérico em escuta.'));
const input = createInterface({ input: process.stdin });
input.on('line', value => { if (value.trim() === 'q') input.close(); });
input.on('close', () => listener.close());
'@ | Set-Content -Encoding utf8 -LiteralPath (Join-Path $Destination 'fixtures/server.cjs')
}

if ($ScenarioSet -ne 'Vite') {
    $null = [IO.Directory]::CreateDirectory($Destination)
    Push-Location -LiteralPath $Destination
    try {
        & dotnet new web -n Sample.Api --no-restore --framework net10.0 | Out-Host
        if ($LASTEXITCODE) { throw 'Falha ao criar Sample.Api.' }
        & dotnet build Sample.Api -c Debug | Out-Host
        if ($LASTEXITCODE) { throw 'Falha no build de Sample.Api.' }
        & npx.cmd --yes --package @angular/cli@21.0.0 ng new sample-web --defaults --skip-git --package-manager npm --ssr=false | Out-Host
        if ($LASTEXITCODE) { throw 'Falha ao preparar o workspace Angular.' }
    } finally { Pop-Location }
}

Write-Output $Destination
