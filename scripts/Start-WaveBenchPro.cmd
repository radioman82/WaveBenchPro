@echo off
setlocal
set "EXE=%~dp0..\bin\Release\net10.0-windows\win-x64\WaveBenchPro.exe"
if not exist "%EXE%" (
  echo ERROR: WaveBenchPro.exe not found:
  echo   %EXE%
  echo Build first with: dotnet build WaveBenchPro.sln -c Release
  pause
  exit /b 1
)
start "" "%EXE%"
endlocal
