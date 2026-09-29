@echo off
chcp 65001 >nul
setlocal
title Python 最新ライブラリ調査ビューア

cd /d "%~dp0"

echo =====================================================
echo  Python 最新ライブラリ調査ビューア
echo =====================================================
echo.

where dotnet >nul 2>&1
if errorlevel 1 goto :nodotnet

set "APP=src\PyLibGuide.App\bin\Release\net10.0-windows\PyLibGuide.App.exe"

if exist "%APP%" goto :run

echo [1/2] 初回のためビルドしています（数分かかります）...
dotnet build PyLibGuide.slnx -c Release -v q --nologo
if errorlevel 1 goto :buildfail

:run
echo [2/2] アプリケーションを起動します...
start "" "%APP%"
endlocal
exit /b 0

:nodotnet
echo.
echo [エラー] .NET SDK が見つかりません。
echo   https://dotnet.microsoft.com/download から .NET 10 SDK を導入してください。
echo.
pause
endlocal
exit /b 1

:buildfail
echo.
echo [エラー] ビルドに失敗しました。上のメッセージを確認してください。
echo.
pause
endlocal
exit /b 1
