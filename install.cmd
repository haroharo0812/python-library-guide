@echo off
chcp 65001 >nul
setlocal
title Python 最新ライブラリ調査ビューア セットアップ

cd /d "%~dp0"

echo =====================================================
echo  Python 最新ライブラリ調査ビューア セットアップ
echo =====================================================
echo.
echo  このスクリプトは次を行います。
echo    1. .NET SDK と SQL Server の確認
echo    2. データベース PyLibGuideDb の作成
echo    3. Release ビルド
echo    4. パラメータシートの取り込み（472 ライブラリ）
echo    5. デスクトップへのショートカット作成
echo.

where dotnet >nul 2>&1
if errorlevel 1 goto :nodotnet

echo [1/5] SQL Server への接続を確認しています...
sqlcmd -S .\SQLEXPRESS -E -l 60 -Q "SELECT 1" >nul 2>&1
if errorlevel 1 goto :nosql
echo       接続できました。

echo [2/5] データベースを作成しています...
rem db フォルダの .sql を番号順にすべて流す（01_schema.sql, 02_spec_update.sql, ...）
for %%F in ("db\*.sql") do (
  echo       %%~nxF
  sqlcmd -S .\SQLEXPRESS -E -f 65001 -b -l 60 -i "%%F"
  if errorlevel 1 goto :dbfail
)

echo [3/5] ビルドしています（数分かかります）...
dotnet build PyLibGuide.slnx -c Release -v q --nologo
if errorlevel 1 goto :buildfail

echo [4/5] パラメータシートを取り込んでいます...
"tools\PyLibGuide.UiSmoke\bin\Release\net10.0-windows\PyLibGuide.UiSmoke.exe" import "Python最新ライブラリ_パラメータシート_v1.0.xlsx"
if errorlevel 1 goto :importfail

echo [5/5] ショートカットを作成しています...
set "APP=%~dp0src\PyLibGuide.App\bin\Release\net10.0-windows\PyLibGuide.App.exe"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$w=New-Object -ComObject WScript.Shell; $p=Join-Path ([Environment]::GetFolderPath('Desktop')) 'Python最新ライブラリ調査ビューア.lnk'; $s=$w.CreateShortcut($p); $s.TargetPath=$env:APP; $s.WorkingDirectory='%~dp0'; $s.Description='Python 最新ライブラリ調査ビューア'; $s.Save()"

echo.
echo =====================================================
echo  セットアップが完了しました。
echo  デスクトップのショートカット、または start.cmd で起動できます。
echo =====================================================
echo.
pause
endlocal
exit /b 0

:nodotnet
echo.
echo [エラー] .NET SDK が見つかりません。
echo   https://dotnet.microsoft.com/download から .NET 10 SDK を導入してください。
goto :fail

:nosql
echo.
echo [エラー] SQL Server ^(.\SQLEXPRESS^) へ接続できません。
echo   サービスが起動しているか確認してください。
echo   別のインスタンスを使う場合は src\PyLibGuide.App\appsettings.json を書き換えてください。
goto :fail

:dbfail
echo.
echo [エラー] データベースの作成に失敗しました。
goto :fail

:buildfail
echo.
echo [エラー] ビルドに失敗しました。
goto :fail

:importfail
echo.
echo [エラー] パラメータシートの取り込みに失敗しました。
echo   Python最新ライブラリ_パラメータシート_v1.0.xlsx が同じフォルダにあるか確認してください。
goto :fail

:fail
echo.
pause
endlocal
exit /b 1
