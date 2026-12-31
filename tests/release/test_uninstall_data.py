"""An isolated NSIS harness exercises cleanup without running the real uninstaller."""

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]
INSTALLER = (ROOT / "installer/DanmakuLite.nsi").read_text(encoding="utf-8")
CLEANUP = (ROOT / "installer/UninstallData.nsh").read_text(encoding="utf-8")
NSIS = Path(os.environ.get("ProgramFiles(x86)", "")) / "NSIS/makensis.exe"
GUID = "0123456789abcdef" * 2
HASH = GUID * 2
PACKAGE = "DanmakuLite-0.10.2-win-x64-Setup.exe"
PORTABLE = "Tools/FFmpeg/9.1"
CHINESE = "Speech/zh-14m-2.0.4"
MULTILINGUAL = "Speech/sensevoice-int8-2.0.4"
HARNESS = r"""
Unicode true
RequestExecutionLevel user
SilentInstall silent
Name "Data cleanup fixture"
OutFile "fixture.exe"
!include "UninstallData.nsh"
!insertmacro DefineDataCleanup "" "$EXEDIR\sandbox"
Section
  Call ClearAppData
  SetErrorLevel $ClearFailed
SectionEnd
"""


class UninstallTests(unittest.TestCase):
    def test_only_confirmed_interactive_uninstalls_can_remove_data(self):
        self.assertIn("UninstPage custom un.ConfirmRemoval un.ReadRemovalChoice", INSTALLER)
        self.assertIn("${NSD_Check} $ClearDataCheck", INSTALLER)
        self.assertIn("${NSD_GetState} $ClearDataCheck $ClearData", INSTALLER)
        self.assertIn('!insertmacro DefineDataCleanup "un." "$LOCALAPPDATA"', INSTALLER)
        install, uninstall = INSTALLER.split('Section "Uninstall"', 1)
        self.assertNotIn("Call un.ClearAppData", install)
        self.assertEqual(1, uninstall.count("Call un.ClearAppData"))
        self.assertIn(
            "${IfNot} ${Silent}\n  ${AndIf} $ClearData == ${BST_CHECKED}\n    Call un.ClearAppData",
            uninstall,
        )
        self.assertLess(uninstall.index(r'Delete "$INSTDIR\${APP}.exe"'), uninstall.index("Call un.ClearAppData"))

    def test_managed_folders_follow_current_model_and_tool_versions(self):
        speech = (ROOT / "src/DanmakuLite.Speech/Installation/SpeechFiles.cs").read_text(encoding="utf-8")
        ffmpeg = (ROOT / "src/DanmakuLite.Core/Services/Ffmpeg/PortableFfmpeg.cs").read_text(encoding="utf-8")
        for model in (CHINESE, MULTILINGUAL):
            self.assertIn(Path(model).name, speech)
            self.assertIn(Path(model).name, CLEANUP)
        self.assertIn(f'const string Version = "{Path(PORTABLE).name}"', ffmpeg)
        self.assertIn(PORTABLE.replace("/", "\\"), CLEANUP)

    def build_fixture(self):
        # Only the data macro is compiled. Its root is fixed to a private child
        # of the temporary executable's directory. No installation or registry.
        for forbidden in ("$INSTDIR", "$LOCALAPPDATA", "$APPDATA", "RegStr", "RMDir /r", "Delete /REBOOTOK"):
            self.assertNotIn(forbidden.lower(), CLEANUP.lower())
        if sys.platform != "win32" or not NSIS.is_absolute() or not NSIS.is_file():
            self.skipTest("The isolated cleanup fixture requires NSIS on Windows.")
        temp = tempfile.TemporaryDirectory(prefix="DanmakuLite-cleanup-")
        self.addCleanup(temp.cleanup)
        work = Path(temp.name)
        (work / "UninstallData.nsh").write_text(CLEANUP, encoding="utf-8")
        (work / "fixture.nsi").write_text(HARNESS, encoding="utf-8")
        subprocess.run(
            [NSIS, "/WX", "/INPUTCHARSET", "UTF8", "/V2", "fixture.nsi"],
            cwd=work, check=True, timeout=30, creationflags=subprocess.CREATE_NO_WINDOW,
        )
        self.fixture = work / "fixture.exe"
        self.data = work / "sandbox/DanmakuLite"
        self.data.mkdir(parents=True)
        return work

    def clean(self, expected=0):
        result = subprocess.run(
            [self.fixture], cwd=self.fixture.parent, timeout=30, creationflags=subprocess.CREATE_NO_WINDOW,
        )
        self.assertEqual(expected, result.returncode)

    def seed(self, *names):
        for name in names:
            target = self.data / name
            target.parent.mkdir(exist_ok=True, parents=True)
            target.write_bytes(b"fixture")

    def test_cleanup_removes_all_managed_files_and_empty_directories(self):
        self.build_fixture()
        self.seed(
            "settings.json", "session.dat", "translation.dat",
            f"session.dat.{GUID}.tmp", f"settings.json.{GUID}.tmp", f"translation.dat.{GUID}.tmp",
            "Diagnostics/performance-20261231-201509-0123abcd.csv",
            f"ImageCache/{HASH}.face", f"ImageCache/{HASH}.img", f"ImageCache/{GUID}.part",
            f"Updates/{PACKAGE}", f"Updates/{PACKAGE}.{GUID}.tmp",
            "Updates/DanmakuLite-65535.0.65535-win-x64-Setup.exe",
            "Updates/DanmakuLite-1.2.3-wpf-scd-win-x64-Setup.exe",
            "Updates/DanmakuLite-1.2.3-avalonia-fdd-win-x64-Setup.exe",
            f"Updates/DanmakuLite-1.2.3-avalonia-scd-win-x64-Setup.exe.{GUID}.tmp",
            "Updates/DanmakuLite-1.2.3-wpf-scd-from-1.0.0-win-x64.dldelta",
            "Updates/DanmakuLite-1.2.3-wpf-fdd-from-1.2.1-win-x64.dldelta",
            "Updates/DanmakuLite-1.2.3-avalonia-fdd-from-0.0.0-win-x64.dldelta",
            f"Updates/DanmakuLite-1.2.3-avalonia-scd-from-0.0.1-win-x64.dldelta.{GUID}.tmp",
            f"{CHINESE}/tokens.txt", f"{CHINESE}/encoder-epoch-99-avg-1.int8.onnx",
            f"{CHINESE}/decoder-epoch-99-avg-1.int8.onnx", f"{CHINESE}/joiner-epoch-99-avg-1.int8.onnx",
            f"{MULTILINGUAL}/model.int8.onnx", f"{MULTILINGUAL}/onnxruntime.dll",
            f"{MULTILINGUAL}/sherpa-onnx-c-api.dll",
            f"{CHINESE}.{GUID}.tmp/org.k2fsa.sherpa.onnx.runtime.win-x64.2.0.4.nupkg",
            f"{PORTABLE}/ffmpeg.exe", f"{PORTABLE}/{GUID}.zip.tmp", f"{PORTABLE}/{GUID}.exe.tmp",
        )
        self.clean()
        self.assertEqual([], list(self.data.rglob("*")))
        self.assertFalse(self.data.exists())
        self.clean()

    def test_unknown_files_directories_and_close_names_are_preserved(self):
        self.build_fixture()
        keep = [
            "settings.json.bak", "translation.dat.tmp", f"session.dat.{'x' * 32}.tmp",
            "Diagnostics/report.csv", "Diagnostics/performance-20261231-201509-0123abcd.csv.bak",
            "Diagnostics/performance-20261231-201509-0123ABCD.csv", "Diagnostics/performance-notes.csv",
            "ImageCache/local.img", f"ImageCache/{HASH}.png", f"ImageCache/{'z' * 64}.img",
            f"ImageCache/{HASH.upper()}.face", f"ImageCache/{HASH[1:]}.face", f"ImageCache/{HASH}1.img",
            f"ImageCache/{GUID.upper()}.part", f"ImageCache/{GUID}.img", f"ImageCache/{HASH}.part",
            f"ImageCache/custom/{HASH}.face", "Updates/setup.exe", f"Updates/{PACKAGE}.tmp",
            "Updates/DanmakuLite-1.2.3.4-win-x64-Setup.exe", "Updates/DanmakuLite-0.01.2-win-x64-Setup.exe",
            "Updates/DanmakuLite-65536.0.0-win-x64-Setup.exe", "Updates/DanmakuLite-0.1.2-win-arm64-Setup.exe",
            "Updates/DanmakuLite-1.2.3-winui-scd-win-x64-Setup.exe",
            "Updates/DanmakuLite-1.2.3-avalonia-scd-from-0.0.01-win-x64.dldelta",
            "Updates/DanmakuLite-1.2.3-wpf-fdd-from-1.65536.0-win-x64.dldelta",
            "Updates/DanmakuLite-1.02.3-wpf-scd-from-0.0.0-win-x64.dldelta",
            "Updates/DanmakuLite-1.2.3-avalonia-fdd-from-1.0.0-win-x64.dldelta.bak",
            f"Updates/{PACKAGE}.{GUID}1.tmp", f"Updates/{PACKAGE}.{'x' * 32}.tmp",
            f"{CHINESE}/notes.txt", "Speech/backup/tokens.txt", f"{CHINESE}.{'z' * 32}.tmp/tokens.txt",
            "Tools/FFmpeg/custom/ffmpeg.exe", f"{PORTABLE}/ffprobe.exe", "Other/session.dat",
            f"{PORTABLE}/custom.zip.tmp", f"{PORTABLE}/{GUID}.tar.tmp",
        ]
        self.seed(*keep, "session.dat", f"ImageCache/{HASH}.img", f"{PORTABLE}/ffmpeg.exe")
        self.clean()
        remaining = [file.relative_to(self.data).as_posix() for file in self.data.rglob("*") if file.is_file()]
        self.assertCountEqual(keep, remaining)

    def test_locked_file_is_reported_and_does_not_stop_the_rest_of_cleanup(self):
        self.build_fixture()
        self.seed("session.dat", "settings.json", f"ImageCache/{HASH}.face")
        session = self.data / "session.dat"
        with session.open("rb") as locked:
            self.clean(expected=1)
            self.assertEqual(b"fixture", locked.read())
            self.assertFalse((self.data / "settings.json").exists())
            self.assertFalse((self.data / "ImageCache").exists())
        self.clean()
        self.assertFalse(self.data.exists())

    def test_junctions_are_not_followed_even_at_the_data_root(self):
        work = self.build_fixture()
        outside = work / "other"
        outside.mkdir()
        sentinels = ["session.dat", f"{HASH}.img", PACKAGE, "tokens.txt", "ffmpeg.exe"]
        for name in sentinels:
            (outside / name).write_bytes(b"outside")
        powershell = Path(os.environ["SystemRoot"]) / "System32/WindowsPowerShell/v1.0/powershell.exe"
        command = "New-Item -ItemType Junction -Path $env:TEST_LINK -Target $env:TEST_TARGET -ErrorAction Stop"
        for relative in ("", "ImageCache", "Updates", CHINESE, PORTABLE):
            link = self.data / relative
            link.parent.mkdir(parents=True, exist_ok=True)
            if link.is_dir():
                link.rmdir()
            subprocess.run(
                [powershell, "-NoProfile", "-NonInteractive", "-Command", command + " | Out-Null"],
                cwd=work, env=dict(os.environ, TEST_LINK=str(link), TEST_TARGET=str(outside)),
                check=True, timeout=30, creationflags=subprocess.CREATE_NO_WINDOW,
            )
            self.assertEqual(outside.resolve(), link.resolve())
            self.clean(expected=1)
            for name in sentinels:
                self.assertEqual(b"outside", (outside / name).read_bytes())
            self.assertEqual(outside.resolve(), link.resolve())
            link.rmdir()
