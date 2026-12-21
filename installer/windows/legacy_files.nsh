; Companion 0.12–0.15 shipped a versioned runtime library. 0.12 and 0.13 also shipped PDBs.
; Old setups replaced the uninstaller without recording every previous runtime filename.
; The sizes and SHA-256 digests below are those of the published x64 packages.
!define Runtime12 "mscordaccore_amd64_amd64_10.0.1326.50504.dll"
!define Runtime13 "mscordaccore_amd64_amd64_10.0.1426.52326.dll"
!define Runtime15 "mscordaccore_amd64_amd64_10.0.1526.53008.dll"

; $3 is the literal filename, $4 its expected size, $5 its SHA-256. Return an exclusive
; handle in $6, zero if absent or different, -1 if an operation failed. Never load a DLL.
Function OpenRetiredFile
  StrCpy $6 0
  System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR\$3") i .r7 ?e'
  Pop $8
  ${If} $7 == -1
    StrCmp $8 2 done failed
  ${EndIf}
  IntOp $7 $7 & 0x410 ; directory or reparse point
  StrCmp $7 0 0 done
  ; GENERIC_READ | DELETE, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT.
  System::Call 'kernel32::CreateFileW(w "$INSTDIR\$3", i 0x80010000, i 0, p 0, i 3, i 0x200000, p 0) p .r6'
  StrCmp $6 -1 failed
  System::Call 'kernel32::GetFileSizeEx(p r6, *l .r7) i .r8'
  StrCmp $8 0 closeFailed
  StrCmp $7 $4 0 different

  ; Allocate only after matching the complete size. Largest input is 1.3 MiB.
  System::Alloc $4
  Pop $7
  StrCmp $7 0 closeFailed
  System::Alloc 32
  Pop $8
  StrCmp $8 0 freeInput
  System::Call 'kernel32::ReadFile(p r6, p r7, i r4, *i .r9, p 0) i .r3'
  StrCmp $3 0 freeBoth
  StrCmp $9 $4 0 freeBoth
  ; BCRYPT_SHA256_ALG_HANDLE on Windows 10 and later, HEXRAW | NOCRLF.
  System::Call 'bcrypt::BCryptHash(p 0x41, p 0, i 0, p r7, i r4, p r8, i 32) i .r3'
  StrCmp $3 0 0 freeBoth
  System::Call 'crypt32::CryptBinaryToStringW(p r8, i 32, i 0x4000000c, w .r9, *i 65) i .r3'
  StrCmp $3 0 freeBoth
  System::Free $8
  System::Free $7
  StrCmp $9 $5 done
  different:
    System::Call 'kernel32::CloseHandle(p r6)'
    StrCpy $6 0
    Return
  freeBoth:
    System::Free $8
  freeInput:
    System::Free $7
  closeFailed:
    System::Call 'kernel32::CloseHandle(p r6)'
  failed:
    StrCpy $6 -1
  done:
FunctionEnd

!macro CheckRetired HANDLE NAME SIZE DIGEST
  StrCpy $3 "${NAME}"
  StrCpy $4 "${SIZE}"
  StrCpy $5 "${DIGEST}"
  Call OpenRetiredFile
  StrCmp $6 -1 releaseFiles
  StrCpy ${HANDLE} $6
!macroend

; Mark exactly the handles checked above for deletion on close (FileDispositionInfo).
; A failed preflight never marks anything. On a later error cancel any pending removals.
!macro Retire HANDLE
  ${If} ${HANDLE} != 0
    StrCpy $6 ${HANDLE}
    System::Call 'kernel32::SetFileInformationByHandle(p r6, i 4, *i 1, i 1) i .r7'
    StrCmp $7 0 releaseFiles
  ${EndIf}
!macroend

!macro CloseRetired HANDLE
  ${If} ${HANDLE} != 0
    StrCpy $6 ${HANDLE}
    ${If} $R5 == 0
      System::Call 'kernel32::SetFileInformationByHandle(p r6, i 4, *i 0, i 1)'
    ${EndIf}
    System::Call 'kernel32::CloseHandle(p r6)'
  ${EndIf}
!macroend

; $1 is the registered version for this directory. Reserve the exact files before opening
; the receipt. Keep the handles in $R0..$R4 until the caller closes or cancels them.
Function PrepareRetiredFiles
  StrCpy $R0 0
  StrCpy $R1 0
  StrCpy $R2 0
  StrCpy $R3 0
  StrCpy $R4 0
  StrCpy $R5 0
  System::Call 'kernel32::GetFileAttributesW(w "$INSTDIR") i .r7'
  IntOp $7 $7 & 0x400
  StrCmp $7 0 0 releaseFiles
  !insertmacro CheckRetired $R0 "${Runtime12}" 1356120 4E2109C88298F0A614AAC82B23310B13835673A8E192A6A8B75C25459E591169
  ${If} $1 != "0.12.0"
    !insertmacro CheckRetired $R1 "${Runtime13}" 1356120 4A9B277D882A52F19B89047748E6AB1043C1582F834B20423C8C7F16A76B6EA3
  ${EndIf}
  ${If} $1 == "0.15.0"
    !insertmacro CheckRetired $R2 "${Runtime15}" 1356120 3EB536B8BD054C0B4A19332D25FFC90787F307B0367BAE4DC222417D8107D247
  ${EndIf}
  ${If} $1 == "0.12.0"
    !insertmacro CheckRetired $R3 Hearthpulse.pdb 237140 BCB992284CEF62601665E126089A6A12B495FEAD7D079A9274557129CCBE2063
    !insertmacro CheckRetired $R4 Hearthpulse.Core.pdb 476692 E0A06CCCFD81FFD6136C16F66E3A455838225CC7FF3D3BF51A73937A00CF923B
  ${ElseIf} $1 == "0.13.0"
    !insertmacro CheckRetired $R3 Hearthpulse.pdb 287676 5F9F2A3174D1B6F0EC7BED6BF0C68822B13843224739FC5D64AE924D54DE749D
    !insertmacro CheckRetired $R4 Hearthpulse.Core.pdb 549540 00DC098785E498123AFBB22DBF7E2688832DEBEAEC32D8443819F270DA94D80F
  ${EndIf}
  !insertmacro Retire $R0
  !insertmacro Retire $R1
  !insertmacro Retire $R2
  !insertmacro Retire $R3
  !insertmacro Retire $R4
  StrCpy $R5 1
  Return
  releaseFiles:
    Call CloseRetiredFiles
FunctionEnd

; With $R5 set the receipt was closed successfully. Otherwise cancel the pending deletes.
Function CloseRetiredFiles
  !insertmacro CloseRetired $R0
  !insertmacro CloseRetired $R1
  !insertmacro CloseRetired $R2
  !insertmacro CloseRetired $R3
  !insertmacro CloseRetired $R4
FunctionEnd

; A previous delta's receipt may list one of the files above. Its name says nothing about
; a replacement created after setup. Never remove these names from a mutable receipt.
!macro SkipRetiredEntries
  ${If} $1 == "${Runtime12}"
  ${OrIf} $1 == "${Runtime13}"
  ${OrIf} $1 == "${Runtime15}"
  ${OrIf} $1 == "Hearthpulse.pdb"
  ${OrIf} $1 == "Hearthpulse.Core.pdb"
    ${Continue}
  ${EndIf}
!macroend
