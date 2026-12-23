@echo off
setlocal
cd /d "%~dp0"
if exist "PrivateData\pair.txt" goto serve
powershell.exe -NoProfile -Command "$ip=Read-Host 'ECS public IPv4'; if ($ip -notmatch '^([0-9]{1,3}\.){3}[0-9]{1,3}$') {exit 2}; & .\FloatRead.Server.exe init $ip 18443; exit $LASTEXITCODE"
if errorlevel 1 goto failure
:serve
echo Pairing code: PrivateData\pair.txt - keep private.
FloatRead.Server.exe serve
if errorlevel 1 goto failure
exit /b 0
:failure
echo Could not start FloatRead. Check IPv4, port 18443 and PrivateData permissions.
pause
exit /b 1
