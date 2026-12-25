<#
  Encerra a API (porta 5080), o frontend (porta 3000) e o worker do CentralPay.
  Uso: dois cliques em parar.cmd, ou: powershell -ExecutionPolicy Bypass -File scripts\parar.ps1
#>
param([switch]$Silencioso)
$ErrorActionPreference = "SilentlyContinue"
$encerrados = 0

# Quem está escutando nas portas do CentralPay.
foreach ($porta in 5080, 3000) {
    # Porta livre faz o Get-NetTCPConnection lançar erro (e ele ignora $ErrorActionPreference): trate como "nada rodando".
    $ids = @()
    try {
        $ids = @(Get-NetTCPConnection -LocalPort $porta -State Listen -ErrorAction Stop | Select-Object -ExpandProperty OwningProcess -Unique)
    } catch { }
    foreach ($id in $ids) {
        if ($id -gt 0) { Stop-Process -Id $id -Force -ErrorAction SilentlyContinue; $encerrados++ }
    }
}

# Worker (não usa porta) e os "dotnet run" / "npm run dev" que abriram esses processos.
$alvos = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue) | Where-Object {
    $_.CommandLine -and (
        $_.CommandLine -match 'CentralPay\.(Api|Worker)' -or
        $_.CommandLine -match "WindowTitle = 'CentralPay - " -or
        ($_.Name -eq 'node.exe' -and $_.CommandLine -match [regex]::Escape((Join-Path (Split-Path -Parent $PSScriptRoot) 'frontend')))
    )
}
foreach ($p in $alvos) { if ($p.ProcessId -ne $PID) { Stop-Process -Id $p.ProcessId -Force -ErrorAction SilentlyContinue; $encerrados++ } }

if (-not $Silencioso) {
    if ($encerrados -gt 0) { Write-Host "CentralPay encerrado." -ForegroundColor Green }
    else { Write-Host "Nada do CentralPay estava rodando." -ForegroundColor Green }
}
