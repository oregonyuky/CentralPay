@echo off
rem Sobe API, worker e frontend do CentralPay. Use "iniciar.cmd atualizar" para baixar a versao nova antes.
set ARGS=
if /i "%~1"=="atualizar" set ARGS=-Atualizar -Limpar
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\iniciar.ps1" %ARGS%
pause
