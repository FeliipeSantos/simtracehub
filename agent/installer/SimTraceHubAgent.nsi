; SimTraceHub Agent installer (NSIS, per-user: no administrator rights).
; Build:  makensis -DVERSION=0.5.0 -DSRC=../dist installer/SimTraceHubAgent.nsi
; The site serves release/SimTraceHubAgentSetup-<version>.zip: zip the new installer after every build (see README).

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"

!ifndef VERSION
  !define VERSION "0.5.0"
!endif
!ifndef SRC
  !define SRC "..\dist"
!endif

!define APPNAME "SimTraceHub Agent"
!define EXE "SimTraceHubAgent.exe"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SimTraceHubAgent"
!define RUNKEY "Software\Microsoft\Windows\CurrentVersion\Run"

Name "${APPNAME}"
OutFile "${SRC}\SimTraceHubAgentSetup-${VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\SimTraceHub Agent"
InstallDirRegKey HKCU "${UNINSTKEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "FileDescription" "${APPNAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "SimTraceHub"
VIAddVersionKey "LegalCopyright" "SimTraceHub"

!define MUI_ICON "..\src\SimTraceHub.Agent\app.ico"
!define MUI_UNICON "..\src\SimTraceHub.Agent\app.ico"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Abrir o ${APPNAME} agora"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "PortugueseBR"

Function CloseRunningAgent
  ; Stops a running agent so the executable can be replaced. Pending batches stay on disk.
  nsExec::Exec 'taskkill /IM ${EXE} /F'
  Pop $0
  Sleep 500
FunctionEnd

Section "SimTraceHub Agent (obrigatório)" SecMain
  SectionIn RO
  Call CloseRunningAgent
  SetOutPath "$INSTDIR"
  File "${SRC}\${EXE}"
  File "/oname=THIRD_PARTY.txt" "..\THIRD_PARTY.md"
  WriteUninstaller "$INSTDIR\Uninstall.exe"

  CreateDirectory "$SMPROGRAMS\SimTraceHub"
  CreateShortcut "$SMPROGRAMS\SimTraceHub\${APPNAME}.lnk" "$INSTDIR\${EXE}"

  WriteRegStr HKCU "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTKEY}" "Publisher" "SimTraceHub"
  WriteRegStr HKCU "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
  WriteRegStr HKCU "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTKEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNINSTKEY}" "EstimatedSize" "$0"
SectionEnd

Section "Iniciar com o Windows" SecAutoStart
  WriteRegStr HKCU "${RUNKEY}" "SimTraceHubAgent" '"$INSTDIR\${EXE}" --minimized'
SectionEnd

Section /o "Atalho na área de trabalho" SecDesktop
  CreateShortcut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXE}"
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "O agente de telemetria (roda perto do relógio do Windows)."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecAutoStart} "Abre o agente automaticamente ao entrar no Windows, para não perder nenhuma sessão."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Cria um atalho na área de trabalho."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "Uninstall"
  Call un.CloseRunningAgent
  DeleteRegValue HKCU "${RUNKEY}" "SimTraceHubAgent"
  Delete "$INSTDIR\${EXE}"
  Delete "$INSTDIR\THIRD_PARTY.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\SimTraceHub\${APPNAME}.lnk"
  RMDir "$SMPROGRAMS\SimTraceHub"
  Delete "$DESKTOP\${APPNAME}.lnk"
  DeleteRegKey HKCU "${UNINSTKEY}"
  ; Settings, logs and not-yet-sent batches in %LOCALAPPDATA%\SimTraceHub\Agent are kept on purpose.
  MessageBox MB_YESNO|MB_DEFBUTTON2 "Apagar também configurações, logs e lotes ainda não enviados?$\n($LOCALAPPDATA\SimTraceHub\Agent)" /SD IDNO IDNO done
    RMDir /r "$LOCALAPPDATA\SimTraceHub\Agent"
  done:
SectionEnd

Function un.CloseRunningAgent
  nsExec::Exec 'taskkill /IM ${EXE} /F'
  Pop $0
  Sleep 500
FunctionEnd
