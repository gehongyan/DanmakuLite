; Only the current user owns this installation. Serialize mutations with the launcher
; and the client's delta writer. The old slot stays untouched until the UI responds.
Var UpdateLock
Var ClientPath

!macro SafeDirectory Path
  System::Call 'kernel32::GetFileAttributesW(w "${Path}") i.r0'
  ${If} $0 != -1
    IntOp $0 $0 & 0x410
    ${If} $0 != 16
      MessageBox MB_OK|MB_ICONSTOP "安装目录异常，请检查目录和链接。" /SD IDOK
      SetErrorLevel 5
      Abort
    ${EndIf}
  ${EndIf}
!macroend

!macro LockInstallation
  !insertmacro SafeDirectory "$INSTDIR"
  !insertmacro SafeDirectory "$INSTDIR\A"
  !insertmacro SafeDirectory "$INSTDIR\B"
  CreateDirectory "$INSTDIR"
  System::Call 'kernel32::CreateFileW(w "$INSTDIR\update.lock", i 0x40000000, i 0, p 0, i 4, i 0x200000, p 0) p.r0'
  ${If} $0 == -1
    MessageBox MB_OK|MB_ICONEXCLAMATION "安装目录正被占用或不可写，请稍后重试。" /SD IDOK
    SetErrorLevel 32
    Abort
  ${EndIf}
  StrCpy $UpdateLock $0
!macroend

!macro UnlockInstallation
  StrCpy $0 $UpdateLock
  System::Call 'kernel32::CloseHandle(p r0)'
  StrCpy $UpdateLock ""
!macroend

!macro WaitForExit Uninstall
  StrCpy $ClientPath "$INSTDIR\${APP}.exe"
  ReadRegStr $0 HKCU "${UNINST_KEY}" "ActiveSlot"
  ${If} $0 == "A"
  ${OrIf} $0 == "B"
    StrCpy $ClientPath "$INSTDIR\$0\DanmakuLite.exe"
    ReadRegStr $1 HKCU "${UNINST_KEY}" "Channel$0"
    ${If} $1 == "avalonia-fdd"
    ${OrIf} $1 == "avalonia-scd"
      StrCpy $ClientPath "$INSTDIR\$0\DanmakuLite.Avalonia.exe"
    ${EndIf}
  ${EndIf}
  StrCpy $2 0
  !if "${Uninstall}" == "no"
    ${If} $AutoUpdate == 1
      StrCpy $2 150
    ${EndIf}
  !endif
  ${If} ${FileExists} "$ClientPath"
    retry:
    ClearErrors
    FileOpen $0 "$ClientPath" a
    ${IfNot} ${Errors}
      FileClose $0
      Goto done
    ${EndIf}
    ${If} $2 > 0
      IntOp $2 $2 - 1
      Sleep 100
      Goto retry
    ${EndIf}
    !if "${Uninstall}" == "yes"
      System::Call 'kernel32::OpenEventW(i 2, i 0, w "${EXIT_EVENT}") p.r1'
      ${If} $1 != 0
        MessageBox MB_YESNO|MB_ICONQUESTION "浮幕仍在运行，是否退出浮幕并继续卸载？" /SD IDNO IDYES close
        System::Call 'kernel32::CloseHandle(p r1)'
        Goto cancelled
        close:
        System::Call 'kernel32::SetEvent(p r1)'
        System::Call 'kernel32::CloseHandle(p r1)'
        StrCpy $2 100
        Goto retry
      ${EndIf}
    !endif
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "请从托盘退出浮幕，确认程序文件可写后重试。" /SD IDCANCEL IDRETRY retry IDCANCEL cancelled
    cancelled:
    SetErrorLevel 32
    Abort
    done:
  ${EndIf}
!macroend
