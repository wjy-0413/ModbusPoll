@echo off
setlocal
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%CSC%" (
  echo [ERROR] csc.exe not found - .NET Framework 4.x required.
  exit /b 1
)

cd /d "%~dp0"

if not exist "app.ico" (
  echo [INFO] generating app.ico ...
  powershell -NoProfile -ExecutionPolicy Bypass -File "tools\make-icon.ps1"
  if errorlevel 1 (
    echo [ERROR] icon generation failed.
    exit /b 1
  )
)

echo [INFO] compiling ...
"%CSC%" /nologo /target:winexe /platform:anycpu /langversion:5 /codepage:65001 /optimize+ /warn:3 ^
  /out:ModbusPoll.exe /win32icon:app.ico /win32manifest:app.manifest ^
  /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Xml.dll ^
  src\Program.cs src\SelfTest.cs ^
  src\Modbus\ModbusMaster.cs src\Modbus\SimulatedSlave.cs ^
  src\Model\Config.cs src\Model\AddressCodec.cs src\Model\WordOrders.cs src\Model\I18n.cs ^
  src\UI\UiTheme.cs src\UI\MainForm.cs src\UI\MainForm.Build.cs src\UI\BlockDialog.cs src\UI\ScanDialog.cs ^
  src\UI\QuickWriteDialog.cs

if errorlevel 1 (
  echo [ERROR] build failed.
  exit /b 1
)

echo [OK] ModbusPoll.exe built.
exit /b 0

