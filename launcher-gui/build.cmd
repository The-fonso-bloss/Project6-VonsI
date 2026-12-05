@echo off
rem Builds VonsI.exe (the window) from VonsI.Launcher.cs.
rem Uses the C# compiler that ships with Windows, so no SDK is needed.
setlocal
set "CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo  Could not find csc.exe from the .NET Framework.
  exit /b 1
)
"%CSC%" /nologo /target:winexe /optimize+ ^
  /out:"%~dp0..\VonsI.exe" ^
  /win32icon:"%~dp0..\assets\vi.ico" ^
  /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Management.dll ^
  "%~dp0VonsI.Launcher.cs"
if errorlevel 1 (
  echo  The build failed. The reason is above.
  exit /b 1
)
echo  Built: %~dp0..\VonsI.exe
