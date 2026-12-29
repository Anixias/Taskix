@echo off
setlocal
set "ROOT=%~dp0.."
if defined TASKIX_INSTALL (set "TARGET=%TASKIX_INSTALL%") else (set "TARGET=%USERPROFILE%\.taskix")
set "STAGING=%TARGET%\staging"
set "SHORTCUTS="
if defined TASKIX_SHORTCUTS set SHORTCUTS="%TASKIX_SHORTCUTS%"

if exist "%STAGING%" rd /s /q "%STAGING%"
echo Building Taskix
dotnet publish "%ROOT%\src\Taskix.App\Taskix.App.csproj" -c Release -r win-x64 --self-contained false -o "%STAGING%\version\app" --nologo -v quiet || goto build
dotnet publish "%ROOT%\src\Taskix.Mcp\Taskix.Mcp.csproj" -c Release -r win-x64 --self-contained false -o "%STAGING%\version\server" --nologo -v quiet || goto build
dotnet publish "%ROOT%\src\Taskix.Launcher\Taskix.Launcher.csproj" -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o "%STAGING%\launcher" --nologo -v quiet || goto build

echo Installing to %TARGET%
start "" /wait "%STAGING%\launcher\Taskix.Launcher.exe" --install "%TARGET%" %SHORTCUTS%
if errorlevel 1 goto install

echo.
echo Installed. Start Taskix from the Start menu.
exit /b 0

:build
echo.
echo The build failed.
exit /b 1

:install
echo.
echo The install failed:
type "%TARGET%\install.log"
exit /b 1
