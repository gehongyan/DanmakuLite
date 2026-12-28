Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
AllowSkipFiles off

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "x64.nsh"
!include "Sections.nsh"
!include "FileFunc.nsh"
!include "nsDialogs.nsh"
!include "UninstallData.nsh"

!define APP "DanmakuLite"
!define BINARY "..\artifacts\win-x64\DanmakuLite.exe"
!define UNINSTALLER "Uninstall-DanmakuLite.exe"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\DanmakuLite"
!define RUNTIME_URL "https://dotnet.microsoft.com/zh-cn/download/dotnet/10.0"
!getdllversion "${BINARY}" V_
!define VERSION "${V_1}.${V_2}.${V_3}"

Name "浮幕"
Caption "浮幕 ${VERSION} 安装"
BrandingText "DanmakuLite  ${VERSION}  ·  Windows x64"
OutFile "..\artifacts\DanmakuLite-${VERSION}-win-x64-Setup.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP}"

!define MUI_ICON "..\src\DanmakuLite\Assets\Floating.ico"
!define MUI_UNICON "${MUI_ICON}"
!define MUI_ABORTWARNING
!define MUI_COMPONENTSPAGE_SMALLDESC
!define MUI_COMPONENTSPAGE_TEXT_TOP "为当前 Windows 用户安装浮幕。请选择要安装的组件。"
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
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "CompanyName" "${APP}"
VIAddVersionKey "FileDescription" "浮幕桌面弹幕姬安装程序"
VIAddVersionKey "FileVersion" "${VERSION}.${V_4}"
VIAddVersionKey "LegalCopyright" "© DanmakuLite"

Var PreviousDir
Var RuntimeFound
Var AutoUpdate
Var ClearDataCheck
Var ClearData

Function un.ConfirmRemoval
  !insertmacro MUI_HEADER_TEXT "卸载浮幕" "卸载前请先从托盘退出浮幕。"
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

!insertmacro DefineDataCleanup "un." "$LOCALAPPDATA"

Function SkipOnAutoUpdate
  ${If} $AutoUpdate == 1
    Abort
  ${EndIf}
FunctionEnd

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
  StrCpy $0 "$0\shared\Microsoft.WindowsDesktop.App"
  ClearErrors
  FindFirst $1 $2 "$0\10.0.*"
  ${If} ${Errors}
    Return
  ${EndIf}
  ${DoWhile} $2 != ""
    ${If} ${FileExists} "$0\$2\PresentationFramework.dll"
      StrCpy $RuntimeFound 1
      ${Break}
    ${EndIf}
    FindNext $1 $2
  ${Loop}
  FindClose $1
FunctionEnd

Function SkipDirectoryOnUpgrade
  ${If} $PreviousDir != ""
    Abort
  ${EndIf}
FunctionEnd

; Never terminate a running instance or silently skip a locked executable.
!macro RequireClosed
  ${If} ${FileExists} "$INSTDIR\${APP}.exe"
    retry:
    ClearErrors
    FileOpen $0 "$INSTDIR\${APP}.exe" a
    ${If} ${Errors}
      MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "无法更新浮幕程序文件。请从托盘退出浮幕，并检查目录写入权限。" /SD IDCANCEL IDRETRY retry
      SetErrorLevel 32
      Abort
    ${EndIf}
    FileClose $0
  ${EndIf}
!macroend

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
      MessageBox MB_OK|MB_ICONSTOP "目标目录已有同名文件，请选择其他目录。" /SD IDOK
      SetErrorLevel 80
      Abort
    ${EndIf}
  ${EndIf}
  !insertmacro RequireClosed
  SetOutPath "$INSTDIR"
  File "${BINARY}"
  ClearErrors
  WriteUninstaller "$INSTDIR\${UNINSTALLER}"
  ${If} ${Errors}
    MessageBox MB_OK|MB_ICONSTOP "无法写入卸载程序，请检查安装目录的写入权限。" /SD IDOK
    SetErrorLevel 5
    Abort
  ${EndIf}

  ClearErrors
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayName" "浮幕"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayVersion" "${VERSION}"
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
  !insertmacro InstallLink "$SMPROGRAMS" "StartShortcut"
SectionEnd

Section /o "创建桌面快捷方式" Desktop
  !insertmacro InstallLink "$DESKTOP" "DesktopShortcut"
SectionEnd

Section "-UpdateShortcuts"
  ${IfNot} ${SectionIsSelected} ${Desktop}
    !insertmacro RemoveLink "$DESKTOP" "DesktopShortcut"
  ${EndIf}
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
  Call CheckDesktopRuntime
  ${If} $RuntimeFound != 1
    MessageBox MB_YESNO|MB_ICONEXCLAMATION "请先安装 Microsoft .NET 10 桌面运行时（Windows x64），再重新运行安装程序。现在打开微软下载页吗？" /SD IDNO IDNO done
    ExecShell "open" "${RUNTIME_URL}"
    done:
    SetErrorLevel 1603
    Quit
  ${EndIf}

  ReadRegStr $PreviousDir HKCU "${UNINST_KEY}" "InstallLocation"
  ${If} $PreviousDir != ""
    StrCpy $INSTDIR "$PreviousDir"
    ${GetParameters} $0
    ClearErrors
    ${GetOptions} $0 "/UPDATE" $1
    ${IfNot} ${Errors}
      StrCpy $AutoUpdate 1
      SetAutoClose true
      ; Allow the app to save its settings and release the executable before RequireClosed.
      Sleep 1200
    ${EndIf}
  ${EndIf}
  ReadRegDWORD $0 HKCU "${UNINST_KEY}" "DesktopShortcut"
  ${If} $0 == 1
    !insertmacro SelectSection ${Desktop}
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
  !insertmacro RequireClosed
  ClearErrors
  Delete "$INSTDIR\${APP}.exe"
  ${If} ${Errors}
    SetErrorLevel 32
    Abort
  ${EndIf}
  !insertmacro RemoveLink "$SMPROGRAMS" "StartShortcut"
  !insertmacro RemoveLink "$DESKTOP" "DesktopShortcut"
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
