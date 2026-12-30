@echo off
dotnet publish -c Release -r win-x64 --self-contained true -o publish || (pause & exit /b 1)
echo Done: publish\SLIPI_CONTROL.exe
pause
