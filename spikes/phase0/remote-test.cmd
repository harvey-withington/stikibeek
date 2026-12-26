@echo off
cd /d "%~dp0"
if "%1"=="admin" goto admin
echo Run this over Remote Desktop with Power Manager II open. Stay connected for now.
dotnet build -c Release -v q --nologo || (pause & exit /b 1)
set LAB=bin\Release\net10.0-windows10.0.22621.0\Phase0Lab.exe
echo Testing ordinary windows. This takes about two minutes.
(%LAB% state & %LAB% probe PowerManager & %LAB% auto) 2>nul > connected-results.txt
echo Windows will now ask for administrator rights for the second part.
powershell -NoProfile -Command "Start-Process -FilePath '%~f0' -ArgumentList admin -Verb RunAs"
exit /b

:admin
echo Wait for the message telling you to disconnect.
bin\Release\net10.0-windows10.0.22621.0\Phase0Lab.exe remote PowerManager 3 7 > remote-results.txt
