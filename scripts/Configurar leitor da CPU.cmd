@echo off
title MACH1 - Configurar leitor da CPU
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Setup-CpuReader.ps1"
if errorlevel 1 (
  echo A configuracao nao foi concluida. Leia a mensagem acima.
  echo.
  pause
)
