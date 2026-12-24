@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0" || exit /b 1
set "compiler=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%compiler%" (
    echo Для запуска нужен .NET Framework 4.8 и 64-разрядная Windows.
    pause
    exit /b 1
)
echo Сборка приложения «Полка»...
"%compiler%" /nologo /out:Stock.exe /r:System.Web.Extensions.dll Stock.cs Database.cs Server.cs
if errorlevel 1 (
    echo Проверьте, что архив распакован и предыдущая копия Stock.exe закрыта.
    pause
    exit /b 1
)
Stock.exe
if errorlevel 1 pause
