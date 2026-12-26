@echo off
title Window Glance
cd /d "%~dp0"

rem Stop a copy that is already running, so the port and files are free.
taskkill /im WindowGlance.exe /f >nul 2>&1

rem Open the page once the app has had time to build and start.
start "" /min cmd /c "timeout /t 10 /nobreak >nul & start http://localhost:8787"

echo Starting Window Glance. Keep this window open; close it to stop.
dotnet run

echo.
echo Window Glance has stopped. Any error is shown above.
pause
