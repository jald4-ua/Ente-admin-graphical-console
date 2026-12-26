@echo off
rem Pasa las pruebas y crea dist\EnteAdmin.exe. Sin tildes a proposito: cmd no las muestra bien.
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
  echo Falta el SDK de .NET 10. Descargalo de https://dotnet.microsoft.com/download/dotnet/10.0
  goto :error
)

echo Ejecutando las pruebas...
dotnet test tests\EnteAdmin.Core.Tests -c Release
if errorlevel 1 goto :error

echo Creando el ejecutable...
dotnet publish src\EnteAdmin.App -c Release -r win-x64 -o dist
if errorlevel 1 goto :error

echo.
echo Listo: %~dp0dist\EnteAdmin.exe
pause
exit /b 0

:error
echo.
echo No se ha podido compilar. Lee el mensaje de arriba.
pause
exit /b 1
