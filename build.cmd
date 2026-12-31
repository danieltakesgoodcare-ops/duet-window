@echo off
rem Builds DuetWindow.exe with the compiler that comes with Windows. Nothing is downloaded.
setlocal
cd /d "%~dp0"
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
set REFS=/r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll
"%CSC%" /nologo /optimize /warn:4 /target:exe /out:test.exe %REFS% DuetWindow.cs || exit /b 1
.\test.exe --test || exit /b 1
del test.exe
"%CSC%" /nologo /optimize /warn:4 /target:winexe /out:DuetWindow.exe %REFS% DuetWindow.cs || exit /b 1
echo Done: DuetWindow.exe
