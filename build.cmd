@echo off
rem Builds InputLock.exe. Add -Release for the final build without the 60 s safety auto-unlock.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" %*
