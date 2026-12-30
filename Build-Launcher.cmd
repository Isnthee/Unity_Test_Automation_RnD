@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "FX=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319"
if not exist "%FX%\csc.exe" set "FX=%SystemRoot%\Microsoft.NET\Framework\v4.0.30319"
"%FX%\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /out:UnityQA.exe ^
  /reference:"%FX%\WPF\WindowsBase.dll" /reference:"%FX%\WPF\PresentationCore.dll" ^
  /reference:"%FX%\WPF\PresentationFramework.dll" /reference:System.Xaml.dll ^
  /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Security.dll ^
  /resource:Tools\Launcher\Launcher.xaml,Launcher.xaml Tools\Launcher\Launcher.cs Tools\Launcher\Tests.cs Tools\Launcher\Qase.cs
if errorlevel 1 (
  popd
  if /i not "%~1"=="--build-only" pause
  exit /b 1
)
if /i not "%~1"=="--build-only" start "" "%CD%\UnityQA.exe"
popd
