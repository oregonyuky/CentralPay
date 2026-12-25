<#
  Sobe o CentralPay para desenvolvimento no Windows: API, worker e frontend, cada um numa janela.
  Uso: dê dois cliques em iniciar.cmd (raiz do projeto) ou rode:
    powershell -ExecutionPolicy Bypass -File scripts\iniciar.ps1 [-Atualizar] [-Limpar]
  -Atualizar  baixa a versão mais nova da branch atual (git pull) antes de subir.
  -Limpar     apaga o cache do Next (.next) antes de subir o frontend.
#>
param([switch]$Atualizar, [switch]$Limpar)
$ErrorActionPreference = "Stop"
$raiz = Split-Path -Parent $PSScriptRoot
$api = Join-Path $raiz "backend\src\CentralPay.Api"
$worker = Join-Path $raiz "backend\src\CentralPay.Worker"
$web = Join-Path $raiz "frontend"

function Info($texto) { Write-Host "==> $texto" -ForegroundColor Cyan }
function Aviso($texto) { Write-Host "AVISO: $texto" -ForegroundColor Yellow }

foreach ($programa in "dotnet", "npm", "git") {
    if (-not (Get-Command $programa -ErrorAction SilentlyContinue)) { throw "O programa '$programa' não foi encontrado. Instale-o e abra uma nova janela." }
}

# Encerra uma execução anterior (mesmas portas e mesmo worker), para não ficar duas versões no ar.
try { & (Join-Path $PSScriptRoot "parar.ps1") -Silencioso } catch { }

if ($Atualizar) {
    Info "Atualizando o código (git pull)..."
    Push-Location $raiz
    try {
        $branch = (git rev-parse --abbrev-ref HEAD).Trim()
        git pull origin $branch
        if ($LASTEXITCODE -ne 0) { throw "git pull falhou. Resolva acima (por exemplo, alterações locais) e rode de novo." }
    } finally { Pop-Location }
}

$envFile = Join-Path $raiz ".env"
if (-not (Test-Path $envFile)) {
    Aviso "Arquivo .env não encontrado em $raiz. O Gmail vai usar a caixa simulada. Para o Gmail real: copy .env.example .env e preencha as chaves Gmail__."
} elseif (-not (Select-String -Path $envFile -Pattern '^\s*Gmail__Mode\s*=\s*Google' -Quiet)) {
    Aviso ".env sem Gmail__Mode=Google: o Gmail vai usar a caixa simulada."
}

$pg = Test-NetConnection -ComputerName localhost -Port 5432 -WarningAction SilentlyContinue -InformationLevel Quiet
if (-not $pg) {
    Aviso "O PostgreSQL não respondeu na porta 5432. Tentando iniciar o serviço..."
    $servico = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($servico) {
        try { Start-Service $servico.Name; Start-Sleep -Seconds 3 }
        catch { Aviso "Não consegui iniciar '$($servico.Name)'. Abra o PowerShell como Administrador e rode: Start-Service $($servico.Name)" }
    } else {
        Aviso "Serviço do PostgreSQL não encontrado. Inicie o banco antes de continuar."
    }
}

function Abrir($titulo, $pasta, $comandos) {
    $script = "`$Host.UI.RawUI.WindowTitle = 'CentralPay - $titulo'; Set-Location '$pasta'; $comandos"
    Start-Process powershell -ArgumentList "-NoExit", "-ExecutionPolicy", "Bypass", "-Command", $script | Out-Null
}

# Compila o backend uma vez só. API e worker compartilham Domain/Application/Infrastructure:
# dois "dotnet run" ao mesmo tempo disputam os mesmos .dll (erro CS2012, arquivo em uso).
Info "Compilando o backend..."
dotnet build (Join-Path $raiz "backend\CentralPay.sln") --nologo -v q
if ($LASTEXITCODE -ne 0) { throw "A compilação do backend falhou. Veja os erros acima." }

Info "Abrindo a API (porta 5080)..."
Abrir "API" $api "`$env:ASPNETCORE_ENVIRONMENT='Development'; `$env:ASPNETCORE_URLS='http://localhost:5080'; dotnet run --no-build --no-launch-profile"

Info "Abrindo o worker..."
Abrir "Worker" $worker "`$env:DOTNET_ENVIRONMENT='Development'; dotnet run --no-build"

$preparo = @()
if ($Limpar -and (Test-Path (Join-Path $web ".next"))) { $preparo += "Remove-Item -Recurse -Force .next" }
if (-not (Test-Path (Join-Path $web "node_modules"))) { $preparo += "npm install" }
$preparo += "npm run dev"
Info "Abrindo o frontend (porta 3000)..."
Abrir "Frontend" $web ($preparo -join "; ")

Info "Esperando a API responder (a primeira vez pode levar 1 a 2 minutos)..."
$ok = $false
for ($i = 0; $i -lt 90; $i++) {
    try {
        if ((Invoke-WebRequest -UseBasicParsing -Uri "http://localhost:5080/health/live" -TimeoutSec 2).StatusCode -eq 200) { $ok = $true; break }
    } catch { }
    Start-Sleep -Seconds 2
}
if (-not $ok) { Aviso "A API não respondeu em 3 minutos. Veja a janela 'CentralPay - API' para o erro." }

Info "Esperando o frontend..."
for ($i = 0; $i -lt 60; $i++) {
    try {
        if ((Invoke-WebRequest -UseBasicParsing -Uri "http://localhost:3000/login" -TimeoutSec 5).StatusCode -eq 200) { break }
    } catch { }
    Start-Sleep -Seconds 2
}

Info "Pronto. Abrindo http://localhost:3000"
Start-Process "http://localhost:3000"
Write-Host ""
Write-Host "Para encerrar tudo: dê dois cliques em parar.cmd (ou feche as três janelas 'CentralPay')." -ForegroundColor Green
