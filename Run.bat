@echo off
rem Starts Win11 Tweak without any visible console window
start "" conhost.exe --headless powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Win11Tweak.ps1"
