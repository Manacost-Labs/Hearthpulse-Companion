; Hearthpulse setup wizard for Windows (NSIS 3, Modern UI 2).
; Built by installer/windows/build.sh, which passes:
;   /DVERSION=x.y.z  /DSOURCE_DIR=<published app>  /DOUT_FILE=<setup exe>  /DUNINSTALL_LIST=<generated nsh>
; Per-user install (no administrator prompt) into %LOCALAPPDATA%\Programs\Hearthpulse.

Unicode true
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "WinVer.nsh"

!ifndef VERSION
  !define VERSION "0.16.0"
!endif
!ifndef SOURCE_DIR
  !error "Pass /DSOURCE_DIR=<folder with the published app>"
!endif
!ifndef OUT_FILE
  !define OUT_FILE "Hearthpulse-Setup-${VERSION}-win-x64.exe"
!endif
!ifndef UNINSTALL_LIST
  !error "Pass /DUNINSTALL_LIST=<generated list of installed files>"
!endif
; build.sh passes /DSIGN_SCRIPT=<installer/windows/sign.sh> only when it signs (Authenticode): the uninstaller is signed
; before it is packed into the setup; the setup itself is signed by build.sh afterwards.
!ifdef SIGN_SCRIPT
  !uninstfinalize 'bash "${SIGN_SCRIPT}" "%1"' = 0
!endif

!define APP_NAME "Hearthpulse"
!define APP_EXE "Hearthpulse.exe"
!define UNINSTALLER "Uninstall Hearthpulse.exe"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\Hearthpulse"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define ASSETS "${__FILEDIR__}\..\assets"

Name "${APP_NAME}"
OutFile "${OUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\Hearthpulse"
InstallDirRegKey HKCU "${UNINSTALL_KEY}" "InstallLocation"
RequestExecutionLevel user
SetCompressor /SOLID lzma
BrandingText "Hearthpulse ${VERSION}"
ShowInstDetails show
ShowUninstDetails show

VIProductVersion "${VERSION}.0"
VIAddVersionKey /LANG=0 "ProductName" "Hearthpulse"
VIAddVersionKey /LANG=0 "FileDescription" "Hearthpulse setup"
VIAddVersionKey /LANG=0 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=0 "LegalCopyright" "Hearthpulse"

; ---- Look ----------------------------------------------------------------------------------
!define MUI_ICON "${ASSETS}\hearthpulse.ico"
!define MUI_UNICON "${ASSETS}\hearthpulse.ico"
!define MUI_WELCOMEFINISHPAGE_BITMAP "${ASSETS}\wizard-side.bmp"
!define MUI_UNWELCOMEFINISHPAGE_BITMAP "${ASSETS}\wizard-side.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "${ASSETS}\wizard-header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "${ASSETS}\wizard-header.bmp"
!define MUI_ABORTWARNING
!define MUI_UNABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_LANGDLL_ALLLANGUAGES
!define MUI_LANGDLL_REGISTRY_ROOT HKCU
!define MUI_LANGDLL_REGISTRY_KEY "Software\Hearthpulse"
!define MUI_LANGDLL_REGISTRY_VALUENAME "InstallerLanguage"

; ---- Pages ---------------------------------------------------------------------------------
!define MUI_WELCOMEPAGE_TITLE "$(WelcomeTitle)"
!define MUI_WELCOMEPAGE_TEXT "$(WelcomeText)"
!insertmacro MUI_PAGE_WELCOME
!define MUI_PAGE_HEADER_TEXT "$(NoticeHeader)"
!define MUI_PAGE_HEADER_SUBTEXT "$(NoticeSubheader)"
!define MUI_LICENSEPAGE_BUTTON "$(^NextBtn)"
!define MUI_LICENSEPAGE_TEXT_TOP "$(NoticeTop)"
!define MUI_LICENSEPAGE_TEXT_BOTTOM "$(NoticeBottom)"
!insertmacro MUI_PAGE_LICENSE "$(ProductNotice)"
; The end-user licence agreement (repository root LICENSE, plain ASCII): Next stays disabled until the box is ticked.
!define MUI_PAGE_HEADER_TEXT "$(LicenseHeader)"
!define MUI_PAGE_HEADER_SUBTEXT "$(LicenseSubheader)"
!define MUI_LICENSEPAGE_TEXT_TOP "$(LicenseTop)"
!define MUI_LICENSEPAGE_TEXT_BOTTOM "$(LicenseBottom)"
!define MUI_LICENSEPAGE_CHECKBOX
!define MUI_LICENSEPAGE_CHECKBOX_TEXT "$(LicenseAccept)"
!insertmacro MUI_PAGE_LICENSE "${__FILEDIR__}\..\..\LICENSE"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "$(RunNow)"
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_WELCOME
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_UNPAGE_FINISH

!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "Italian"
!insertmacro MUI_LANGUAGE "Russian"
!insertmacro MUI_RESERVEFILE_LANGDLL

LicenseLangString ProductNotice ${LANG_ENGLISH} "${__FILEDIR__}\notice.txt"
LicenseLangString ProductNotice ${LANG_ITALIAN} "${__FILEDIR__}\notice.txt"
LicenseLangString ProductNotice ${LANG_RUSSIAN} "${__FILEDIR__}\notice.ru.txt"

; ---- Texts ---------------------------------------------------------------------------------
LangString WelcomeTitle ${LANG_ENGLISH} "Welcome to Hearthpulse ${VERSION}"
LangString WelcomeTitle ${LANG_ITALIAN} "Benvenuto in Hearthpulse ${VERSION}"
LangString WelcomeTitle ${LANG_RUSSIAN} "Установка Hearthpulse ${VERSION}"
LangString WelcomeText ${LANG_ENGLISH} "Hearthpulse is a Hearthstone companion: deck tracker, Battlegrounds advisor, in-game overlay and match history.$\r$\n$\r$\nIt only reads Hearthstone's own log files and a few read-only values. It never changes the game and never shows hidden information.$\r$\n$\r$\nClose Hearthpulse before continuing. Click Next to continue."
LangString WelcomeText ${LANG_ITALIAN} "Hearthpulse è un compagno per Hearthstone: deck tracker, consigli per Battaglia, overlay in gioco e cronologia delle partite.$\r$\n$\r$\nLegge solo i file di log di Hearthstone e alcuni valori in sola lettura. Non modifica mai il gioco e non mostra informazioni nascoste.$\r$\n$\r$\nChiudi Hearthpulse prima di continuare. Fai clic su Avanti per continuare."
LangString WelcomeText ${LANG_RUSSIAN} "С Hearthpulse вы сможете следить за картами в колоде, смотреть подсказки для Полей сражений и возвращаться к своим партиям в истории.$\r$\n$\r$\nПриложение читает журналы и отдельные данные клиента Hearthstone. Оно не меняет игру и не показывает скрытые карты соперника.$\r$\n$\r$\nЗакройте Hearthpulse и нажмите «Далее»."
LangString NoticeHeader ${LANG_ENGLISH} "Before you install"
LangString NoticeHeader ${LANG_ITALIAN} "Prima di installare"
LangString NoticeHeader ${LANG_RUSSIAN} "Перед установкой"
LangString NoticeSubheader ${LANG_ENGLISH} "How Hearthpulse works, shortcuts and credits."
LangString NoticeSubheader ${LANG_ITALIAN} "Come funziona Hearthpulse, scorciatoie e crediti."
LangString NoticeSubheader ${LANG_RUSSIAN} "Работа приложения, данные, сочетания клавиш и источники."
LangString NoticeTop ${LANG_ENGLISH} "Please read the following notes about Hearthpulse."
LangString NoticeTop ${LANG_ITALIAN} "Leggi le note seguenti su Hearthpulse."
LangString NoticeTop ${LANG_RUSSIAN} "Ознакомьтесь с информацией о Hearthpulse."
LangString NoticeBottom ${LANG_ENGLISH} "Click Next to continue."
LangString NoticeBottom ${LANG_ITALIAN} "Fai clic su Avanti per continuare."
LangString NoticeBottom ${LANG_RUSSIAN} "Чтобы продолжить, нажмите «Далее»."
LangString LicenseHeader ${LANG_ENGLISH} "Licence agreement"
LangString LicenseHeader ${LANG_ITALIAN} "Contratto di licenza"
LangString LicenseHeader ${LANG_RUSSIAN} "Лицензионное соглашение"
LangString LicenseSubheader ${LANG_ENGLISH} "Please review the licence terms before installing Hearthpulse."
LangString LicenseSubheader ${LANG_ITALIAN} "Leggi i termini di licenza prima di installare Hearthpulse."
LangString LicenseSubheader ${LANG_RUSSIAN} "Перед установкой ознакомьтесь с условиями лицензии."
LangString LicenseTop ${LANG_ENGLISH} "Press Page Down to see the rest of the agreement."
LangString LicenseTop ${LANG_ITALIAN} "Il contratto è in inglese, che è il testo vincolante. Premi Pag giù per leggere il resto."
LangString LicenseTop ${LANG_RUSSIAN} "Соглашение составлено на английском языке. Для прокрутки нажмите Page Down."
LangString LicenseBottom ${LANG_ENGLISH} "If you accept the terms of the agreement, tick the box below. You must accept the agreement to install Hearthpulse."
LangString LicenseBottom ${LANG_ITALIAN} "Se accetti i termini del contratto, seleziona la casella qui sotto. Per installare Hearthpulse devi accettare il contratto."
LangString LicenseBottom ${LANG_RUSSIAN} "Для установки нужно принять условия соглашения. Если вы согласны, поставьте галочку ниже."
LangString LicenseAccept ${LANG_ENGLISH} "I accept the terms of the licence agreement"
LangString LicenseAccept ${LANG_ITALIAN} "Accetto i termini del contratto di licenza"
LangString LicenseAccept ${LANG_RUSSIAN} "Я принимаю условия лицензионного соглашения"
LangString RunNow ${LANG_ENGLISH} "Start Hearthpulse now"
LangString RunNow ${LANG_ITALIAN} "Avvia Hearthpulse ora"
LangString RunNow ${LANG_RUSSIAN} "Запустить Hearthpulse"
LangString SecAppName ${LANG_ENGLISH} "Hearthpulse (required)"
LangString SecAppName ${LANG_ITALIAN} "Hearthpulse (obbligatorio)"
LangString SecAppName ${LANG_RUSSIAN} "Hearthpulse (обязательно)"
LangString SecAppDesc ${LANG_ENGLISH} "The app, its overlay and the uninstaller."
LangString SecAppDesc ${LANG_ITALIAN} "L'app, il suo overlay e il programma di disinstallazione."
LangString SecAppDesc ${LANG_RUSSIAN} "Приложение, игровой оверлей и программа удаления."
LangString SecDesktopName ${LANG_ENGLISH} "Desktop shortcut"
LangString SecDesktopName ${LANG_ITALIAN} "Collegamento sul desktop"
LangString SecDesktopName ${LANG_RUSSIAN} "Ярлык на рабочем столе"
LangString SecDesktopDesc ${LANG_ENGLISH} "Puts a Hearthpulse icon on your desktop."
LangString SecDesktopDesc ${LANG_ITALIAN} "Aggiunge l'icona di Hearthpulse al desktop."
LangString SecDesktopDesc ${LANG_RUSSIAN} "Создать ярлык Hearthpulse на рабочем столе."
LangString SecMenuName ${LANG_ENGLISH} "Start menu shortcut"
LangString SecMenuName ${LANG_ITALIAN} "Collegamento nel menu Start"
LangString SecMenuName ${LANG_RUSSIAN} "Ярлык в меню «Пуск»"
LangString SecMenuDesc ${LANG_ENGLISH} "Adds Hearthpulse to the Start menu."
LangString SecMenuDesc ${LANG_ITALIAN} "Aggiunge Hearthpulse al menu Start."
LangString SecMenuDesc ${LANG_RUSSIAN} "Добавить Hearthpulse в меню «Пуск»."
LangString UnSecAppName ${LANG_ENGLISH} "Hearthpulse"
LangString UnSecAppName ${LANG_ITALIAN} "Hearthpulse"
LangString UnSecAppName ${LANG_RUSSIAN} "Hearthpulse"
LangString UnSecAppDesc ${LANG_ENGLISH} "Removes the app, its shortcuts and its autostart entry."
LangString UnSecAppDesc ${LANG_ITALIAN} "Rimuove l'app, i collegamenti e l'avvio automatico."
LangString UnSecAppDesc ${LANG_RUSSIAN} "Удалить приложение, его ярлыки и запись автозапуска."
LangString UnSecDataName ${LANG_ENGLISH} "My match history and settings"
LangString UnSecDataName ${LANG_ITALIAN} "Cronologia partite e impostazioni"
LangString UnSecDataName ${LANG_RUSSIAN} "История матчей и настройки"
LangString UnSecDataDesc ${LANG_ENGLISH} "Also deletes your recorded games, settings and cached card art. Leave unticked to keep them for a later reinstall."
LangString UnSecDataDesc ${LANG_ITALIAN} "Elimina anche le partite registrate, le impostazioni e le immagini in cache. Lascia deselezionato per conservarle."
LangString UnSecDataDesc ${LANG_RUSSIAN} "Удалить также записи игр, настройки и кэш изображений. Оставьте флажок снятым, чтобы сохранить их."
LangString AppInUse ${LANG_ENGLISH} "Setup cannot replace the installed copy. Close Hearthpulse and choose Retry. If it is already closed, check that you can write to the installation folder."
LangString AppInUse ${LANG_ITALIAN} "Impossibile modificare la copia installata. Chiudi Hearthpulse e scegli Riprova. Se è già chiuso, controlla di poter scrivere nella cartella di installazione."
LangString AppInUse ${LANG_RUSSIAN} "Файлы программы заняты или недоступны. Закройте Hearthpulse и нажмите «Повторить». Если приложение уже закрыто, проверьте доступ к папке установки."
LangString Needs64Bit ${LANG_ENGLISH} "Hearthpulse needs 64-bit Windows 10 or 11.$\r$\n$\r$\nThis PC runs 32-bit Windows, so Hearthpulse cannot run on it."
LangString Needs64Bit ${LANG_ITALIAN} "Hearthpulse richiede Windows 10 o 11 a 64 bit.$\r$\n$\r$\nQuesto PC usa Windows a 32 bit, quindi Hearthpulse non può funzionare."
LangString Needs64Bit ${LANG_RUSSIAN} "Для Hearthpulse нужна 64-разрядная версия Windows 10 или 11. На этом компьютере установлена 32-разрядная Windows."
LangString NeedsWin10 ${LANG_ENGLISH} "Hearthpulse needs Windows 10 or 11."
LangString NeedsWin10 ${LANG_ITALIAN} "Hearthpulse richiede Windows 10 o 11."
LangString NeedsWin10 ${LANG_RUSSIAN} "Для Hearthpulse нужна Windows 10 или 11."
LangString NeedsWin11Arm ${LANG_ENGLISH} "On PCs with an ARM processor, Hearthpulse needs Windows 11."
LangString NeedsWin11Arm ${LANG_ITALIAN} "Sui PC con processore ARM, Hearthpulse richiede Windows 11."
LangString NeedsWin11Arm ${LANG_RUSSIAN} "На компьютере с процессором ARM для Hearthpulse нужна Windows 11."

LangString ReceiptFailed ${LANG_ENGLISH} "Setup could not save the list of files to remove on uninstall. Free up disk space and close any program using the installation folder, then try again."
LangString ReceiptFailed ${LANG_ITALIAN} "Impossibile salvare l'elenco dei file da rimuovere durante la disinstallazione. Libera spazio su disco e chiudi le applicazioni che usano la cartella di installazione, poi riprova."
LangString ReceiptFailed ${LANG_RUSSIAN} "Не удалось сохранить список файлов для удаления. Проверьте свободное место и закройте программы, которые используют папку установки. Затем нажмите «Повторить»."

LangString ReceiptInUse ${LANG_ENGLISH} "Cannot read the list of installed files. Close any program using the installation folder and choose Retry."
LangString ReceiptInUse ${LANG_ITALIAN} "Impossibile leggere l'elenco dei file installati. Chiudi le applicazioni che usano la cartella di installazione e scegli Riprova."
LangString ReceiptInUse ${LANG_RUSSIAN} "Не удалось прочитать список установленных файлов. Закройте программы, использующие папку установки, и нажмите «Повторить»."

; ---- Helpers -------------------------------------------------------------------------------
; The updater waits for its own process. For a manual install or uninstall, check only the target
; executable. Another portable or preview instance can be recording a match in a different folder.
!macro RequireAppClosed
  checkTarget:
    IfFileExists "$INSTDIR\${APP_EXE}" 0 targetAvailable
    ; GENERIC_WRITE, exclusive, OPEN_EXISTING. Never create or truncate the file.
    System::Call 'kernel32::CreateFileW(w "$INSTDIR\${APP_EXE}", i 0x40000000, i 0, p 0, i 3, i 0, p 0) p .r0'
    ${If} $0 == -1
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(AppInUse)" /SD IDCANCEL IDRETRY checkTarget
      SetErrorLevel 1
      Abort
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r0)'
  targetAvailable:
!macroend

; Full upgrades through 0.15.0 could leave several versions of this runtime component in place.
; Do not claim a file just because it has the same name as one of the published builds.
!macro RecordOldRuntime BUILD REVISION
  StrCpy $3 "mscordaccore_amd64_amd64_10.0.${BUILD}.${REVISION}.dll"
  ${If} ${FileExists} "$INSTDIR\$3"
    ClearErrors
    GetDLLVersion "$INSTDIR\$3" $4 $5
    ${IfNot} ${Errors}
      IntOp $6 ${BUILD} << 16
      IntOp $6 $6 | ${REVISION}
      ${If} $4 = 0x000A0000
      ${AndIf} $5 = $6
        FileWrite $0 "$3$\r$\n"
        IfErrors closeFailedReceipt
      ${EndIf}
    ${EndIf}
    ClearErrors
  ${EndIf}
!macroend

; Only the 0.12.0 and 0.13.0 packages included these symbols. Avoid taking over matching
; names on a clean install or a developer's PDB of a different size.
!macro RemoveOldSymbols NAME SIZE
  ClearErrors
  FileOpen $3 "$INSTDIR\${NAME}" r
  ${IfNot} ${Errors}
    FileSeek $3 0 END $4
    FileClose $3
    ${IfNot} ${Errors}
    ${AndIf} $4 = ${SIZE}
      Delete "$INSTDIR\${NAME}"
    ${EndIf}
  ${EndIf}
  ClearErrors
!macroend

; Each full setup replaces the old uninstaller. Save the exact versioned names alongside delta
; additions before replacing any installed file. A silent update must fail if the list is busy.
Function RecordPlayerFiles
  retryReceipt:
    !insertmacro RequireAppClosed
    ReadRegStr $1 HKCU "${UNINSTALL_KEY}" "DisplayVersion"
    ReadRegStr $2 HKCU "${UNINSTALL_KEY}" "InstallLocation"
    ClearErrors
    FileOpen $0 "$INSTDIR\uninstall-extra.txt" a
    IfErrors receiptFailed
    FileSeek $0 0 END
    IfErrors closeFailedReceipt
    ; Only inspect earlier builds of the registered installation at this location.
    ${If} $2 == $INSTDIR
    ${AndIf} ${FileExists} "$INSTDIR\${APP_EXE}"
      ${If} $1 == "0.12.0"
      ${OrIf} $1 == "0.13.0"
      ${OrIf} $1 == "0.14.0"
      ${OrIf} $1 == "0.15.0"
        !insertmacro RecordOldRuntime 1326 50504
        ${If} $1 != "0.12.0"
          !insertmacro RecordOldRuntime 1426 52326
        ${EndIf}
        ${If} $1 == "0.15.0"
          !insertmacro RecordOldRuntime 1526 53008
        ${EndIf}
      ${EndIf}
    ${EndIf}
    !include "${UNINSTALL_LIST}.player"
    IfErrors closeFailedReceipt
    FileClose $0
    IfErrors receiptFailed
    ${If} $2 == $INSTDIR
    ${AndIf} ${FileExists} "$INSTDIR\${APP_EXE}"
      ${If} $1 == "0.12.0"
        !insertmacro RemoveOldSymbols Hearthpulse.pdb 237140
        !insertmacro RemoveOldSymbols Hearthpulse.Core.pdb 476692
      ${ElseIf} $1 == "0.13.0"
        !insertmacro RemoveOldSymbols Hearthpulse.pdb 287676
        !insertmacro RemoveOldSymbols Hearthpulse.Core.pdb 549540
      ${EndIf}
    ${EndIf}
    Return
  closeFailedReceipt:
    FileClose $0
  receiptFailed:
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(ReceiptFailed)" /SD IDCANCEL IDRETRY retryReceipt
    SetErrorLevel 1
    Abort
FunctionEnd

Function .onInit
  !insertmacro MUI_LANGDLL_DISPLAY
  ; The app is 64-bit and needs Windows 10 or later. Say so here instead of installing
  ; something Windows refuses to start ("This app can't run on your PC").
  ${IfNot} ${RunningX64}
    MessageBox MB_ICONSTOP|MB_OK "$(Needs64Bit)" /SD IDOK
    Abort
  ${EndIf}
  ${IfNot} ${AtLeastBuild} 10240
    MessageBox MB_ICONSTOP|MB_OK "$(NeedsWin10)" /SD IDOK
    Abort
  ${EndIf}
  ; ARM PCs run 64-bit (x64) apps only from Windows 11 on.
  ${If} ${IsNativeARM64}
  ${AndIfNot} ${AtLeastBuild} 22000
    MessageBox MB_ICONSTOP|MB_OK "$(NeedsWin11Arm)" /SD IDOK
    Abort
  ${EndIf}
FunctionEnd

; Both the compiled file list and the delta receipt use the same path rules as delta.py.
; $0 is the open receipt. $1 is relative, with a final backslash only on directories.
; Never follow a folder link, even when removing a file from the original setup.
Function un.RemoveRecordedPath
  StrLen $2 $1
  StrCpy $6 $1 1 -1
  ${If} $6 == "\"
    IntOp $2 $2 - 1
  ${EndIf}
  ${If} $2 <= 0
  ${OrIf} $2 > 200
    Return
  ${EndIf}
  System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR") i .r6'
  IntOp $6 $6 & 0x400
  StrCmp $6 0 0 skipPath
  StrCpy $9 ""
  StrCpy $3 0
  StrCpy $5 ""
  StrCpy $7 "\"
  nextLetter:
    StrCpy $4 $1 1 $3
    ${If} $4 == ""
      ${If} $7 == "\"
        RMDir "$INSTDIR\$5"
        Return
      ${EndIf}
      Goto checkPart
    ${EndIf}
    ${If} $7 == "\"
      StrCmp $4 "\" skipPath
      StrCmp $4 " " skipPath
    ${EndIf}
    StrCmp $4 "\" checkPart
    StrCpy $R0 0
  checkLetter:
    StrCpy $R1 "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._+ -" 1 $R0
    StrCmp $R1 "" skipPath
    StrCmpS $R1 $4 validLetter
    IntOp $R0 $R0 + 1
    Goto checkLetter
  validLetter:
    StrCpy $9 "$9$4"
    Goto appendLetter
  checkPart:
    StrCmp $7 "." skipPath
    StrCmp $7 " " skipPath
    ; A device name is reserved with any extension. Inspect up to the first dot.
    StrCpy $R1 ""
    StrCpy $R0 0
  deviceStem:
    StrCpy $R2 $9 1 $R0
    StrCmp $R2 "." checkDevice
    StrCmp $R2 "" checkDevice
    StrCpy $R1 "$R1$R2"
    IntOp $R0 $R0 + 1
    IntCmp $R0 5 allowedPart deviceStem allowedPart
  checkDevice:
    StrCmp $R1 "CON" skipPath
    StrCmp $R1 "PRN" skipPath
    StrCmp $R1 "AUX" skipPath
    StrCmp $R1 "NUL" skipPath
    StrCpy $R2 $R1 3
    ${If} $R2 == "COM"
    ${OrIf} $R2 == "LPT"
      StrCpy $R2 $R1 1 3
      ${If} $R2 >= 1
      ${AndIf} $R2 <= 9
        Return
      ${EndIf}
    ${EndIf}
  allowedPart:
    StrCpy $9 ""
    System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR\$5") i .r6'
    IntOp $6 $6 & 0x400 ; FILE_ATTRIBUTE_REPARSE_POINT, also set for INVALID_FILE_ATTRIBUTES
    StrCmp $6 0 0 skipPath
    ${If} $4 == ""
      Delete "$INSTDIR\$5"
      Return
    ${EndIf}
  appendLetter:
    StrCpy $5 "$5$4"
    StrCpy $7 $4
    IntOp $3 $3 + 1
    Goto nextLetter
  skipPath:
FunctionEnd

Function un.onInit
  !insertmacro MUI_UNGETLANGUAGE
FunctionEnd

; ---- Install -------------------------------------------------------------------------------
Section "$(SecAppName)" SecApp
  SectionIn RO
  SetOutPath "$INSTDIR"
  Call RecordPlayerFiles
  File /r "${SOURCE_DIR}\*.*"
  ; Every file is this version's now: a backup or copy a failed delta update left next to the folder (DeltaUpdate.cs)
  ; is no longer needed.
  RMDir /r "$INSTDIR.update-old"
  RMDir /r "$INSTDIR.update-new"
  WriteUninstaller "$INSTDIR\${UNINSTALLER}"

  ; Apps & features entry.
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "Hearthpulse"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "Hearthpulse"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\${UNINSTALLER}"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\${UNINSTALLER}" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" "$0"
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "$(SecDesktopName)" SecDesktop
  CreateShortcut "$DESKTOP\Hearthpulse.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
SectionEnd

Section "$(SecMenuName)" SecMenu
  CreateShortcut "$SMPROGRAMS\Hearthpulse.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecApp} "$(SecAppDesc)"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "$(SecDesktopDesc)"
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMenu} "$(SecMenuDesc)"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

; ---- Uninstall -----------------------------------------------------------------------------
Section "un.$(UnSecAppName)" UnSecApp
  SectionIn RO
  openReceipt:
  !insertmacro RequireAppClosed
  ; Earlier installations may have no list. An access error is not an absent file.
  System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR\uninstall-extra.txt") i .r4 ?e'
  Pop $5
  ${If} $4 == -1
    StrCmp $5 2 receiptDone receiptFailed
  ${EndIf}
  IntOp $4 $4 & 0x411 ; read-only, directory or reparse point
  StrCmp $4 0 0 receiptFailed
  ; GENERIC_READ | DELETE, no sharing. Keep the handle across both passes so a reader
  ; cannot lock the list or replace it between the preflight and the removals.
  System::Call 'kernel32::CreateFileW(w "$INSTDIR\uninstall-extra.txt", i 0x80010000, i 0, p 0, i 3, i 0x200000, p 0) p .r0'
  StrCmp $0 -1 receiptFailed
  ; FileRead signals errors and EOF alike. Read to the measured end before touching any file.
  ClearErrors
  FileSeek $0 0 END $R4
  IfErrors closeReceipt
  FileSeek $0 0 SET
  IfErrors closeReceipt
  readReceipt:
    FileRead $0 $1
    IfErrors 0 readReceipt
    ClearErrors
    FileSeek $0 0 CUR $R5
    IfErrors closeReceipt
    StrCmp $R5 $R4 0 closeReceipt
    FileSeek $0 0 SET
    IfErrors closeReceipt
  receiptChecked:
    ; Paths are relative to the app folder. A final "\" marks an empty folder to remove.
    StrCpy $8 0
    ${Do}
      ClearErrors
      FileRead $0 $1
      ${If} ${Errors}
        ${ExitDo}
      ${EndIf}
      ; A buffer-sized chunk is not a new path. Discard its continuation up to the
      ; next newline and resume with the following complete entry.
      StrCpy $2 $1 1 -1
      ${If} $2 != "$\n"
        StrCpy $8 1
        ${Continue}
      ${EndIf}
      StrCmp $8 0 skipContinuation
      StrCpy $8 0
      ${Continue}
    skipContinuation:
      StrCpy $1 $1 -1
      StrCpy $2 $1 1 -1
      ${If} $2 == "$\r"
        StrCpy $1 $1 -1
      ${EndIf}
      Call un.RemoveRecordedPath
    ${Loop}
    ClearErrors
    FileSeek $0 0 CUR $R5
    IfErrors closeReceipt
    StrCmp $R5 $R4 0 closeReceipt
    FileClose $0
    ClearErrors
    Delete "$INSTDIR\uninstall-extra.txt"
    IfErrors receiptFailed
    Goto receiptDone
  closeReceipt:
    FileClose $0
  receiptFailed:
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "$(ReceiptInUse)" /SD IDCANCEL IDRETRY openReceipt
    SetErrorLevel 1
    Abort
  receiptDone:
  Delete "$DESKTOP\Hearthpulse.lnk"
  Delete "$SMPROGRAMS\Hearthpulse.lnk"
  DeleteRegValue HKCU "${RUN_KEY}" "Hearthpulse"

  ; Only the files this setup installed (generated at build time), never the whole folder blindly.
  !include "${UNINSTALL_LIST}"
  Delete "$INSTDIR\${UNINSTALLER}"
  RMDir "$INSTDIR"

  DeleteRegKey HKCU "${UNINSTALL_KEY}"
  DeleteRegKey HKCU "Software\Hearthpulse"
SectionEnd

Section /o "un.$(UnSecDataName)" UnSecData
  RMDir /r "$APPDATA\Hearthpulse"
SectionEnd

!insertmacro MUI_UNFUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${UnSecApp} "$(UnSecAppDesc)"
  !insertmacro MUI_DESCRIPTION_TEXT ${UnSecData} "$(UnSecDataDesc)"
!insertmacro MUI_UNFUNCTION_DESCRIPTION_END
