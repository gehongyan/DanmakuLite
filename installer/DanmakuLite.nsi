Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 32
SetDatablockOptimize on
AllowSkipFiles off

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "Sections.nsh"
!include "FileFunc.nsh"
!include "nsDialogs.nsh"
!include "UninstallData.nsh"

!define APP "DanmakuLite"
!include "${BOOTSTRAP}\PackageFiles.nsh"
!ifdef TEST_ROOT
  !ifndef ISOLATED_BOOTSTRAP
    !error "Test installs require an isolated registration."
  !endif
!else
  !ifdef ISOLATED_BOOTSTRAP
    !error "Test bootstrap requires a test-only installation root."
  !endif
!endif
!include "UpdateSlots.nsh"
!define UNINSTALLER "Uninstall-DanmakuLite.exe"
!if "${CHANNEL}" == "wpf-fdd"
  !define RUNTIME
  !define DESKTOP_RUNTIME
  !define REQUIREMENT "Microsoft .NET 10 桌面运行时"
!else if "${CHANNEL}" == "avalonia-fdd"
  !define RUNTIME
  !define REQUIREMENT "Microsoft .NET 10 运行时"
!endif

!define RUNTIME_URL "https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0"
!ifdef TEST_ROOT
  !define STARTMENU "${TEST_ROOT}\Menu"
  !define DESKTOP_DIR "${TEST_ROOT}\Desktop"
  InstallDir "${TEST_ROOT}\App"
!else
  !define STARTMENU "$SMPROGRAMS"
  !define DESKTOP_DIR "$DESKTOP"
  InstallDir "$LOCALAPPDATA\Programs\${APP}"
!endif

!getdllversion "${PAYLOAD}\${CLIENT}" V_
!define VERSION "${V_1}.${V_2}.${V_3}"

Name "浮幕"
Caption "浮幕 ${VERSION} 安装"
BrandingText "DanmakuLite  ·  ${FLAVOR}  ·  Windows x64"
OutFile "${OUTPUT}"

!define MUI_ICON "..\src\DanmakuLite\Assets\Floating.ico"
!define MUI_UNICON "${MUI_ICON}"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_COMPONENTSPAGE_TEXT_TOP "为当前 Windows 用户安装浮幕（${FLAVOR}）。请选择要安装的组件。"
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnAutoUpdate
!insertmacro MUI_PAGE_COMPONENTS
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipDirectoryOnUpgrade
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP}.exe"
!define MUI_FINISHPAGE_RUN_TEXT "启动浮幕"
!define MUI_FINISHPAGE_TEXT "从开始菜单打开浮幕，输入房间号或扫码登录。$\r$\n$\r$\n老板键默认关闭，可在设置中录制。关闭窗口后，程序会在托盘继续运行。"
!define MUI_PAGE_CUSTOMFUNCTION_PRE SkipOnAutoUpdate
!insertmacro MUI_PAGE_FINISH

UninstPage custom un.ConfirmRemoval un.ReadRemovalChoice
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"

VIProductVersion "${VERSION}.${V_4}"
VIAddVersionKey "ProductName" "浮幕"
VIAddVersionKey "Comments" "${CHANNEL}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "${APP}"
VIAddVersionKey "FileDescription" "浮幕桌面弹幕姬安装程序"
VIAddVersionKey "FileVersion" "${VERSION}.${V_4}"
VIAddVersionKey "LegalCopyright" "© DanmakuLite"

Var PreviousDir
Var Slot
Var Active
!ifdef RUNTIME
Var RuntimeFound
!endif
Var AutoUpdate
Var ClearDataCheck
Var ClearData

Function un.ConfirmRemoval
  !insertmacro MUI_HEADER_TEXT "卸载浮幕" "若浮幕仍在运行，卸载前将询问是否退出。"
  nsDialogs::Create 1018
  Pop $0
  ${If} $0 == error
    SetErrorLevel 1603
    Quit
  ${EndIf}
  ${NSD_CreateLabel} 0 0 100% 28u "将移除以下位置的浮幕及其快捷方式。$\r$\n$INSTDIR"
  Pop $0
  ${NSD_CreateCheckbox} 0 33u 100% 15u "同时清除浮幕数据"
  Pop $ClearDataCheck
  ${NSD_Check} $ClearDataCheck
  ${NSD_CreateLabel} 12u 51u 94% 43u "删除本机登录凭据、设置、翻译密钥、字幕模型、图片缓存、更新包和浮幕下载的便携版 FFmpeg。删除后无法恢复。"
  Pop $0
  ${NSD_CreateLabel} 12u 96u 94% 20u "取消勾选即可保留这些数据，方便以后重新安装。"
  Pop $0
  nsDialogs::Show
FunctionEnd

Function un.ReadRemovalChoice
  ${NSD_GetState} $ClearDataCheck $ClearData
FunctionEnd

!ifdef TEST_ROOT
  !insertmacro DefineDataCleanup "un." "${TEST_ROOT}\Data"
!else
  !insertmacro DefineDataCleanup "un." "$LOCALAPPDATA"
!endif

Function SkipOnAutoUpdate
  ${If} $AutoUpdate == 1
    Abort
  ${EndIf}
FunctionEnd

!ifdef RUNTIME
; Check actual runtime files. The setup registry can retain old patch entries.
Function CheckDesktopRuntime
  ReadEnvStr $0 "DOTNET_ROOT_X64"
  Call CheckDotnetRoot
  ReadEnvStr $0 "DOTNET_ROOT"
  Call CheckDotnetRoot
  SetRegView 32
  ReadRegStr $0 HKLM "SOFTWARE\dotnet\Setup\InstalledVersions\x64" "InstallLocation"
  Call CheckDotnetRoot
  StrCpy $0 "$PROGRAMFILES64\dotnet"
  Call CheckDotnetRoot
FunctionEnd

Function CheckDotnetRoot
  ${If} $0 == ""
  ${OrIf} $RuntimeFound == 1
    Return
  ${EndIf}
  StrCpy $3 "$0\shared\Microsoft.NETCore.App"
  StrCpy $4 "coreclr.dll"
  Call CheckRuntimeFiles
  !ifdef DESKTOP_RUNTIME
    ${If} $RuntimeFound == 1
      StrCpy $3 "$0\shared\Microsoft.WindowsDesktop.App"
      StrCpy $4 "PresentationFramework.dll"
      Call CheckRuntimeFiles
    ${EndIf}
  !endif
FunctionEnd

; Accept only stable 10.0.x directories, matching the client preflight.
Function CheckRuntimeFiles
  StrCpy $RuntimeFound 0
  ClearErrors
  FindFirst $1 $2 "$3\10.0.*"
  ${If} ${Errors}
    Return
  ${EndIf}
  ${DoWhile} $2 != ""
    StrCpy $5 $2 "" 5
    StrLen $6 $5
    System::Call 'shlwapi::StrSpnW(w r5, w "0123456789") i.r7'
    ${If} $6 > 0
    ${AndIf} $6 <= 5
    ${AndIf} $6 == $7
      IntOp $7 $5 + 0
      ${If} $5 S== $7
      ${AndIf} $7 <= 65535
      ${AndIf} ${FileExists} "$3\$2\$4"
        StrCpy $RuntimeFound 1
        ${Break}
      ${EndIf}
    ${EndIf}
    FindNext $1 $2
  ${Loop}
  FindClose $1
FunctionEnd

!endif

Function SkipDirectoryOnUpgrade
  ${If} $PreviousDir != ""
    Abort
  ${EndIf}
FunctionEnd

; Leave pre-existing links alone and only remove links created by this installer.
!macro InstallLink Folder Flag
  ReadRegDWORD $0 HKCU "${UNINST_KEY}" "${Flag}"
  ${If} $0 == 1
  ${OrIfNot} ${FileExists} "${Folder}\浮幕.lnk"
    ClearErrors
    CreateShortcut "${Folder}\浮幕.lnk" "$INSTDIR\${APP}.exe"
    ${IfNot} ${Errors}
      WriteRegDWORD HKCU "${UNINST_KEY}" "${Flag}" 1
    ${EndIf}
  ${EndIf}
!macroend

!macro RemoveLink Folder Flag
  ReadRegDWORD $0 HKCU "${UNINST_KEY}" "${Flag}"
  ${If} $0 == 1
    Delete "${Folder}\浮幕.lnk"
    DeleteRegValue HKCU "${UNINST_KEY}" "${Flag}"
  ${EndIf}
!macroend

Section "浮幕和开始菜单快捷方式" Main
  SectionIn RO
  ${If} $PreviousDir == ""
    ${If} ${FileExists} "$INSTDIR\${APP}.exe"
    ${OrIf} ${FileExists} "$INSTDIR\${UNINSTALLER}"
    ${OrIf} ${FileExists} "$INSTDIR\A\*.*"
    ${OrIf} ${FileExists} "$INSTDIR\B\*.*"
      MessageBox MB_OK|MB_ICONSTOP "目标目录已有同名文件，请选择其他目录。" /SD IDOK
      SetErrorLevel 80
      Abort
    ${EndIf}
  ${EndIf}

  !insertmacro LockInstallation
  !insertmacro WaitForExit "no"
  SetOutPath "$INSTDIR"
  ReadRegStr $Active HKCU "${UNINST_KEY}" "ActiveSlot"
  ${If} $Active == ""
  ${AndIf} $PreviousDir != ""
  ${AndIf} ${FileExists} "$INSTDIR\${APP}.exe"
    ; Keep an exact rollback copy of the previous single-file WPF installation.
    ${If} ${FileExists} "$INSTDIR\A\*.*"
    ${OrIf} ${FileExists} "$INSTDIR\B\*.*"
      SetErrorLevel 80
      Abort
    ${EndIf}
    CreateDirectory "$INSTDIR\A"
    System::Call 'kernel32::CopyFileW(w "$INSTDIR\${APP}.exe", w "$INSTDIR\A\${APP}.exe", i 1) i.r0'
    ${If} $0 == 0
      SetErrorLevel 5
      Abort
    ${EndIf}
    StrCpy $Active "A"
    ReadRegStr $0 HKCU "${UNINST_KEY}" "DisplayVersion"
    WriteRegStr HKCU "${UNINST_KEY}" "ChannelA" "wpf-fdd"
    WriteRegStr HKCU "${UNINST_KEY}" "VersionA" $0
    WriteRegStr HKCU "${UNINST_KEY}" "ActiveSlot" "A"
  ${EndIf}
  ${If} $Active == "A"
    StrCpy $Slot "B"
  ${ElseIf} $Active == "B"
  ${OrIf} $Active == ""
    StrCpy $Slot "A"
  ${Else}
    SetErrorLevel 1605
    Abort
  ${EndIf}
  DeleteRegValue HKCU "${UNINST_KEY}" "PendingSlot"
  DeleteRegValue HKCU "${UNINST_KEY}" "TrialSlot"
  !insertmacro CleanSlot "$INSTDIR\$Slot"
  ${If} ${FileExists} "$INSTDIR\$Slot\*.*"
    MessageBox MB_OK|MB_ICONSTOP "备用目录存在其他文件或文件被占用，已保留当前版本。" /SD IDOK
    SetErrorLevel 32
    Abort
  ${EndIf}

  SetOutPath "$INSTDIR\$Slot"
  File "${PAYLOAD}\*"
  SetOutPath "$INSTDIR"
  File /oname=DanmakuLite.new "${BOOTSTRAP}\DanmakuLite.exe"
  ClearErrors
  WriteUninstaller "$INSTDIR\${UNINSTALLER}"
  WriteRegStr HKCU "${UNINST_KEY}" "Version$Slot" "${VERSION}"
  WriteRegStr HKCU "${UNINST_KEY}" "Channel$Slot" "${CHANNEL}"
  WriteRegDWORD HKCU "${UNINST_KEY}" "UpdateProtocol" 1
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayName" "浮幕"
  WriteRegStr HKCU "${UNINST_KEY}" "Publisher" "${APP}"
  WriteRegStr HKCU "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayIcon" '"$INSTDIR\${APP}.exe",0'
  WriteRegStr HKCU "${UNINST_KEY}" "UninstallString" '"$INSTDIR\${UNINSTALLER}"'
  WriteRegStr HKCU "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\${UNINSTALLER}" /S'
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoRepair" 1
  SectionGetSize ${Main} $0
  WriteRegDWORD HKCU "${UNINST_KEY}" "EstimatedSize" $0
  ${If} ${Errors}
    MessageBox MB_OK|MB_ICONSTOP "无法写入当前用户的安装信息。" /SD IDOK
    SetErrorLevel 5
    Abort
  ${EndIf}

  System::Call 'kernel32::MoveFileExW(w "$INSTDIR\DanmakuLite.new", w "$INSTDIR\${APP}.exe", i 9) i.r0'
  ${If} $0 == 0
    MessageBox MB_OK|MB_ICONSTOP "无法替换启动程序，请检查文件占用和安装权限。" /SD IDOK
    SetErrorLevel 32
    Abort
  ${EndIf}
  ClearErrors
  ${If} $Active == ""
    WriteRegStr HKCU "${UNINST_KEY}" "ActiveSlot" "$Slot"
    WriteRegStr HKCU "${UNINST_KEY}" "DisplayVersion" "${VERSION}"
  ${Else}
    WriteRegStr HKCU "${UNINST_KEY}" "PendingSlot" "$Slot"
  ${EndIf}
  ${If} ${Errors}
    SetErrorLevel 5
    Abort
  ${EndIf}
  !insertmacro InstallLink "${STARTMENU}" "StartShortcut"
SectionEnd

Section /o "创建桌面快捷方式" Desktop
  !insertmacro InstallLink "${DESKTOP_DIR}" "DesktopShortcut"
SectionEnd

Section "-UpdateShortcuts"
  ${IfNot} ${SectionIsSelected} ${Desktop}
    !insertmacro RemoveLink "${DESKTOP_DIR}" "DesktopShortcut"
  ${EndIf}
  !insertmacro UnlockInstallation
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${Main} "安装弹幕姬，支持扫码登录、浏览弹幕和礼物、发送弹幕。"
  !insertmacro MUI_DESCRIPTION_TEXT ${Desktop} "在当前用户的桌面添加浮幕图标。"
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInit
  SetShellVarContext current
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "浮幕需要 64 位 Windows。" /SD IDOK
    SetErrorLevel 1633
    Quit
  ${EndIf}
!ifdef RUNTIME
  Call CheckDesktopRuntime
  ${If} $RuntimeFound != 1
    MessageBox MB_YESNO|MB_ICONEXCLAMATION "请先安装 ${REQUIREMENT}（Windows x64），再重新运行安装程序。现在打开微软下载页吗？" /SD IDNO IDNO done
    ExecShell "open" "${RUNTIME_URL}"
    done:
    SetErrorLevel 1603
    Quit
  ${EndIf}
!endif

  ReadRegStr $PreviousDir HKCU "${UNINST_KEY}" "InstallLocation"
  ${If} $PreviousDir != ""
    StrCpy $INSTDIR "$PreviousDir"
    ${GetParameters} $0
    ClearErrors
    ${GetOptions} $0 "/UPDATE" $1
    ${IfNot} ${Errors}
      StrCpy $AutoUpdate 1
      SetAutoClose true
    ${EndIf}
  ${EndIf}
  ReadRegDWORD $0 HKCU "${UNINST_KEY}" "DesktopShortcut"
  ${If} $0 == 1
    !insertmacro SelectSection ${Desktop}
  ${EndIf}
FunctionEnd

Function .onInstFailed
  ; An in-app update already closed the old client. Reopen the still-active slot
  ; if this installer held the lock but could not finish staging its payload.
  ${If} $AutoUpdate == 1
  ${AndIf} $UpdateLock != ""
  ${AndIf} $PreviousDir == $INSTDIR
  ${AndIf} ${FileExists} "$INSTDIR\${APP}.exe"
    !insertmacro UnlockInstallation
    Exec '"$INSTDIR\${APP}.exe"'
  ${EndIf}
FunctionEnd

Function .onInstSuccess
  ${If} $AutoUpdate == 1
    ClearErrors
    Exec '"$INSTDIR\${APP}.exe"'
    ${If} ${Errors}
      MessageBox MB_OK|MB_ICONEXCLAMATION "更新已安装。请从开始菜单重新打开浮幕。" /SD IDOK
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Uninstall"
  SetShellVarContext current
  ReadRegStr $0 HKCU "${UNINST_KEY}" "InstallLocation"
  ${If} $0 != $INSTDIR
    SetErrorLevel 1605
    Abort
  ${EndIf}
  !insertmacro LockInstallation
  !insertmacro WaitForExit "yes"
  !insertmacro CleanSlot "$INSTDIR\A"
  !insertmacro CleanSlot "$INSTDIR\B"
  Delete "$INSTDIR\DanmakuLite.new"
  ClearErrors
  Delete "$INSTDIR\${APP}.exe"
  ${If} ${Errors}
    SetErrorLevel 32
    Abort
  ${EndIf}
  !insertmacro RemoveLink "${STARTMENU}" "StartShortcut"
  !insertmacro RemoveLink "${DESKTOP_DIR}" "DesktopShortcut"
  !insertmacro UnlockInstallation
  Delete "$INSTDIR\update.lock"
  ; A silent uninstall never confirms the optional data removal.
  ${IfNot} ${Silent}
  ${AndIf} $ClearData == ${BST_CHECKED}
    Call un.ClearAppData
    ${If} $ClearFailed == 1
      MessageBox MB_OK|MB_ICONEXCLAMATION "部分浮幕数据无法清除，请检查文件占用、权限或目录链接。"
    ${EndIf}
  ${EndIf}
  DeleteRegKey HKCU "${UNINST_KEY}"
  Delete "$INSTDIR\${UNINSTALLER}"
  RMDir "$INSTDIR"
SectionEnd
