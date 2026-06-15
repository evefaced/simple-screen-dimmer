@echo off
REM Builds SimpleScreenDimmer.exe using the C# compiler that ships inside
REM Windows. No SDK, no downloads, no admin rights. Two steps: render the
REM icon from the same source, then compile it into the exe.
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo Could not find the built-in C# compiler. Is .NET Framework 4.x present?
  pause
  exit /b 1
)

set OUT=%~dp0SimpleScreenDimmer.exe
set ICO=%~dp0app.ico
set REFS=/reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll

REM 1) temp build to render the .ico from the same drawing code
"%CSC%" /nologo /target:winexe /optimize+ /out:"%~dp0_tmp.exe" %REFS% "%~dp0ScreenDimmer.cs"
if errorlevel 1 ( echo Build failed. & pause & exit /b 1 )
"%~dp0_tmp.exe" --genicon "%ICO%"
del "%~dp0_tmp.exe" >nul 2>&1

REM 2) real build with the icon embedded
"%CSC%" /nologo /target:winexe /optimize+ /win32icon:"%ICO%" /out:"%OUT%" %REFS% "%~dp0ScreenDimmer.cs"
if errorlevel 1 ( echo Build failed. & pause & exit /b 1 )
echo Build OK  -^>  SimpleScreenDimmer.exe
