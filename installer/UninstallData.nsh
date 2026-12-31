; Only the known data layout is visited. Never use the installation directory or
; command-line parameters to choose a data root. Unknown files keep their folders.
!include "LogicLib.nsh"

Var ClearFailed

; $8 is the directory/reparse attribute mask, $9 is the literal checked path.
!macro DataAttributes PATH
  StrCpy $9 "${PATH}"
  System::Call 'kernel32::GetFileAttributesW(w r9) i.r8'
  ${If} $8 != -1
    IntOp $8 $8 & 0x410
    ${If} $8 >= 0x400
      StrCpy $ClearFailed 1
    ${EndIf}
  ${EndIf}
!macroend

!macro DeleteDataFile PATH
  !insertmacro DataAttributes "${PATH}"
  ${If} $8 == 0
    ClearErrors
    Delete "$9"
    ${If} ${Errors}
      StrCpy $ClearFailed 1
    ${EndIf}
  ${EndIf}
!macroend

; $0 is the search handle, $1 is the name as found on disk. $2 becomes the
; canonical name after removing an optional .<32 lowercase hex digits>.tmp.
!macro DataNames DIRECTORY
  FindFirst $0 $1 "${DIRECTORY}\*"
  ${DoWhile} $1 != ""
!macroend

!macro EndDataNames
    FindNext $0 $1
  ${Loop}
  FindClose $0
!macroend

!macro DataNameWithoutStagingSuffix
  StrCpy $2 $1
  StrCpy $3 $1 1 -37
  StrCpy $4 $1 4 -4
  ${If} $3 == "."
  ${AndIf} $4 S== ".tmp"
    StrCpy $3 $1 32 -36
    System::Call 'shlwapi::StrSpnW(w r3, w "0123456789abcdef") i.r4'
    ${If} $4 == 32
      StrCpy $2 $1 -37
    ${EndIf}
  ${EndIf}
!macroend

!macro DefineDataCleanup PREFIX LOCAL
Function ${PREFIX}ClearAppData
  StrCpy $ClearFailed 0
  StrCpy $R0 "${LOCAL}"
  ; Refuse empty, relative, UNC or truncated paths. Check every ancestor before
  ; looking up its children, including the application data folder itself.
  StrCpy $3 $R0 2 1
  StrLen $4 $R0
  ${If} $3 != ":\"
  ${OrIf} $4 <= 3
  ${OrIf} $4 > 768
    StrCpy $ClearFailed 1
    Return
  ${EndIf}
  StrCpy $R0 "$R0\DanmakuLite"
  StrCpy $3 3
  ${Do}
    StrCpy $4 $R0 1 $3
    ${If} $4 == "\"
    ${OrIf} $4 == ""
      StrCpy $5 $R0 $3
      !insertmacro DataAttributes "$5"
      ${If} $8 != 16
        Return
      ${EndIf}
    ${EndIf}
    IntOp $3 $3 + 1
  ${LoopUntil} $4 == ""

  !insertmacro DataNames "$R0"
    !insertmacro DataNameWithoutStagingSuffix
    ${If} $2 S== "settings.json"
    ${OrIf} $2 S== "session.dat"
    ${OrIf} $2 S== "translation.dat"
      !insertmacro DeleteDataFile "$R0\$1"
    ${EndIf}
  !insertmacro EndDataNames

  Call ${PREFIX}ClearDiagnostics
  Call ${PREFIX}ClearImages
  Call ${PREFIX}ClearUpdates
  Call ${PREFIX}ClearSpeech
  Call ${PREFIX}ClearPortableFfmpeg
  RMDir "$R0"
FunctionEnd

; Only managed performance-yyyyMMdd-HHmmss-xxxxxxxx.csv recordings, never exported reports.
Function ${PREFIX}ClearDiagnostics
  StrCpy $R1 "$R0\Diagnostics"
  !insertmacro DataAttributes "$R1"
  ${If} $8 != 16
    Return
  ${EndIf}
  !insertmacro DataNames "$R1"
    StrLen $2 $1
    StrCpy $3 $1 12
    StrCpy $4 $1 1 20
    StrCpy $5 $1 1 27
    StrCpy $6 $1 4 36
    ${If} $2 == 40
    ${AndIf} $3 S== "performance-"
    ${AndIf} $4 == "-"
    ${AndIf} $5 == "-"
    ${AndIf} $6 S== ".csv"
      StrCpy $2 $1 8 12
      StrCpy $3 $1 6 21
      StrCpy $4 $1 8 28
      System::Call 'shlwapi::StrSpnW(w r2, w "0123456789") i.r5'
      System::Call 'shlwapi::StrSpnW(w r3, w "0123456789") i.r6'
      System::Call 'shlwapi::StrSpnW(w r4, w "0123456789abcdef") i.r7'
      ${If} $5 == 8
      ${AndIf} $6 == 6
      ${AndIf} $7 == 8
        !insertmacro DeleteDataFile "$R1\$1"
      ${EndIf}
    ${EndIf}
  !insertmacro EndDataNames
  RMDir "$R1"
FunctionEnd

Function ${PREFIX}ClearImages
  StrCpy $R1 "$R0\ImageCache"
  !insertmacro DataAttributes "$R1"
  ${If} $8 != 16
    Return
  ${EndIf}
  !insertmacro DataNames "$R1"
    System::Call 'shlwapi::StrSpnW(w r1, w "0123456789abcdef") i.r2'
    StrCpy $3 $1 "" $2
    ${If} $2 == 64
      ${If} $3 S== ".img"
      ${OrIf} $3 S== ".face"
        !insertmacro DeleteDataFile "$R1\$1"
      ${EndIf}
    ${ElseIf} $2 == 32
    ${AndIf} $3 S== ".part"
      !insertmacro DeleteDataFile "$R1\$1"
    ${EndIf}
  !insertmacro EndDataNames
  RMDir "$R1"
FunctionEnd

; Consume exactly three canonical decimal components. Invalid input leaves no suffix.
Function ${PREFIX}TakeUpdateVersion
  ${For} $4 1 3
    System::Call 'shlwapi::StrSpnW(w r3, w "0123456789") i.r5'
    ${If} $5 < 1
    ${OrIf} $5 > 5
      ${Break}
    ${EndIf}
    StrCpy $6 $3 $5
    IntOp $7 $6 + 0
    ${If} $6 != $7
    ${OrIf} $7 > 65535
      ${Break}
    ${EndIf}
    StrCpy $3 $3 "" $5
    ${If} $4 == 3
      Return
    ${EndIf}
    StrCpy $6 $3 1
    ${If} $6 != "."
      ${Break}
    ${EndIf}
    StrCpy $3 $3 "" 1
  ${Next}
  StrCpy $3 ""
FunctionEnd

Function ${PREFIX}ClearUpdates
  StrCpy $R1 "$R0\Updates"
  !insertmacro DataAttributes "$R1"
  ${If} $8 != 16
    Return
  ${EndIf}
  !insertmacro DataNames "$R1"
    !insertmacro DataNameWithoutStagingSuffix
    StrCpy $3 $2 12
    ${If} $3 S== "DanmakuLite-"
      StrCpy $3 $2 "" 12
      Call ${PREFIX}TakeUpdateVersion
      ${If} $3 S== "-win-x64-Setup.exe"
      ${OrIf} $3 S== "-wpf-scd-win-x64-Setup.exe"
      ${OrIf} $3 S== "-avalonia-fdd-win-x64-Setup.exe"
      ${OrIf} $3 S== "-avalonia-scd-win-x64-Setup.exe"
        !insertmacro DeleteDataFile "$R1\$1"
      ${Else}
        StrCpy $4 $3 14
        StrCpy $5 $3 19
        ${If} $4 S== "-wpf-fdd-from-"
        ${OrIf} $4 S== "-wpf-scd-from-"
          StrCpy $3 $3 "" 14
        ${ElseIf} $5 S== "-avalonia-fdd-from-"
        ${OrIf} $5 S== "-avalonia-scd-from-"
          StrCpy $3 $3 "" 19
        ${Else}
          StrCpy $3 ""
        ${EndIf}
        Call ${PREFIX}TakeUpdateVersion
        ${If} $3 S== "-win-x64.dldelta"
          !insertmacro DeleteDataFile "$R1\$1"
        ${EndIf}
      ${EndIf}
    ${EndIf}
  !insertmacro EndDataNames
  RMDir "$R1"
FunctionEnd

Function ${PREFIX}ClearSpeech
  StrCpy $R1 "$R0\Speech"
  !insertmacro DataAttributes "$R1"
  ${If} $8 != 16
    Return
  ${EndIf}
  !insertmacro DataNames "$R1"
    !insertmacro DataNameWithoutStagingSuffix
    ${If} $2 S== "zh-14m-2.0.4"
    ${OrIf} $2 S== "sensevoice-int8-2.0.4"
      StrCpy $R2 "$R1\$1"
      !insertmacro DataAttributes "$R2"
      ${If} $8 == 16
        !insertmacro DeleteDataFile "$R2\org.k2fsa.sherpa.onnx.runtime.win-x64.2.0.4.nupkg"
        !insertmacro DeleteDataFile "$R2\onnxruntime.dll"
        !insertmacro DeleteDataFile "$R2\sherpa-onnx-c-api.dll"
        !insertmacro DeleteDataFile "$R2\tokens.txt"
        ${If} $2 S== "zh-14m-2.0.4"
          !insertmacro DeleteDataFile "$R2\encoder-epoch-99-avg-1.int8.onnx"
          !insertmacro DeleteDataFile "$R2\decoder-epoch-99-avg-1.int8.onnx"
          !insertmacro DeleteDataFile "$R2\joiner-epoch-99-avg-1.int8.onnx"
        ${Else}
          !insertmacro DeleteDataFile "$R2\model.int8.onnx"
        ${EndIf}
        RMDir "$R2"
      ${EndIf}
    ${EndIf}
  !insertmacro EndDataNames
  RMDir "$R1"
FunctionEnd

Function ${PREFIX}ClearPortableFfmpeg
  !insertmacro DataAttributes "$R0\Tools"
  ${If} $8 != 16
    Return
  ${EndIf}
  !insertmacro DataAttributes "$R0\Tools\FFmpeg"
  ${If} $8 == 16
    StrCpy $R1 "$R0\Tools\FFmpeg\9.1"
    !insertmacro DataAttributes "$R1"
    ${If} $8 == 16
      !insertmacro DeleteDataFile "$R1\ffmpeg.exe"
      !insertmacro DataNames "$R1"
        System::Call 'shlwapi::StrSpnW(w r1, w "0123456789abcdef") i.r2'
        ${If} $2 == 32
          StrCpy $3 $1 "" 32
          ${If} $3 S== ".zip.tmp"
          ${OrIf} $3 S== ".exe.tmp"
            !insertmacro DeleteDataFile "$R1\$1"
          ${EndIf}
        ${EndIf}
      !insertmacro EndDataNames
      RMDir "$R1"
    ${EndIf}
    RMDir "$R0\Tools\FFmpeg"
  ${EndIf}
  RMDir "$R0\Tools"
FunctionEnd
!macroend
