@echo off
rem Encerra API, worker e frontend do CentralPay.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\parar.ps1"
pause
