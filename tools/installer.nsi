Unicode true
!include "MUI2.nsh"
!ifndef SRC
  !define SRC "..\publish"
!endif
!ifndef OUT
  !define OUT "PCPulse-Setup.exe"
!endif
Name "PC Pulse"
OutFile "${OUT}"
InstallDir "$LOCALAPPDATA\Programs\PC Pulse"
RequestExecutionLevel user
SetCompressor /SOLID lzma
!define MUI_ICON "..\Assets\pcpulse.ico"
!define MUI_UNICON "..\Assets\pcpulse.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\PCPulse.exe"
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"
!insertmacro MUI_LANGUAGE "English"
!define UKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\PCPulse"

Section
  ; закрываем запущенную копию, чтобы заменить файл
  nsExec::Exec 'taskkill /IM PCPulse.exe /F'
  SetOutPath "$INSTDIR"
  File "${SRC}\PCPulse.exe"
  WriteUninstaller "$INSTDIR\uninstall.exe"
  CreateShortcut "$SMPROGRAMS\PC Pulse.lnk" "$INSTDIR\PCPulse.exe"
  CreateShortcut "$DESKTOP\PC Pulse.lnk" "$INSTDIR\PCPulse.exe"
  WriteRegStr HKCU "${UKEY}" "DisplayName" "PC Pulse"
  WriteRegStr HKCU "${UKEY}" "DisplayVersion" "1.0.0"
  WriteRegStr HKCU "${UKEY}" "DisplayIcon" "$INSTDIR\PCPulse.exe"
  WriteRegStr HKCU "${UKEY}" "UninstallString" '"$INSTDIR\uninstall.exe"'
SectionEnd

Section "Uninstall"
  nsExec::Exec 'taskkill /IM PCPulse.exe /F'
  Delete "$INSTDIR\PCPulse.exe"
  Delete "$INSTDIR\uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\PC Pulse.lnk"
  Delete "$DESKTOP\PC Pulse.lnk"
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "PCPulse"
  DeleteRegKey HKCU "${UKEY}"
  MessageBox MB_YESNO|MB_ICONQUESTION "Удалить также историю и настройки PC Pulse?" /SD IDNO IDNO keep
    RMDir /r "$LOCALAPPDATA\PCPulse"
  keep:
SectionEnd
