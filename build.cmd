@echo off
setlocal EnableExtensions DisableDelayedExpansion
pushd "%~dp0" || exit /b 1
if not exist "bin\" mkdir "bin" || exit /b 1
set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" exit /b 1
set "WB=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\WPF"
set "META=%WINDIR%\System32\WinMetadata"
set "COMMON=/reference:%META%\Windows.Foundation.winmd /reference:%META%\Windows.System.winmd /reference:System.Runtime.dll /reference:System.Security.dll /reference:%WB%\WindowsBase.dll /reference:%WB%\UIAutomationClient.dll /reference:%WB%\UIAutomationTypes.dll /nologo /optimize+ /codepage:65001 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll"
"%CSC%" %COMMON% /win32manifest:"AgentGlance.manifest" /win32icon:"NeedMeYet.ico" /resource:"NeedMeYet.ico",NeedMeYet.ico /target:winexe /out:"bin\NeedMeYet.exe" "AgentGlance.cs" "Themes.cs" "Bottle.cs" "CodeFall.cs" "IdleWorlds.cs" "Illustrations.cs" "Bear.cs" "Brand.cs" "NightLight.cs" "Quiet.cs" "RoundType.cs" "SessionIcons.cs" "VelvetMenu.cs" "WorkScenes.cs" "StatusFace.cs" "PocketFace.cs" "Display.cs" "ConnectionProbe.cs" "ConnectionPage.cs" "ReliabilityBook.cs" "ReliabilityEvidence.cs" "ReliabilityMonitor.cs" "ReliabilityPage.cs" "ActiveBreaks.cs" "BreakPanel.cs" "TitleLayout.cs" "FrameClock.cs" "DesktopMetadata.cs" "ResultInbox.cs" "DesktopConversation.cs" "DesktopDirectory.cs" "ThemePreview.cs" "CardRoute.cs" "CardTouch.cs"
if errorlevel 1 exit /b 1
popd
exit /b 0
