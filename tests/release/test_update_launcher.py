"""Exercise the real Win32 slot switch with a synthetic child and a unique registration."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import uuid

if sys.platform == "win32":
    import winreg

ROOT = Path(__file__).resolve().parents[2]
CSC = Path(os.environ.get("SystemRoot", "")) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"


@unittest.skipUnless(sys.platform == "win32", "Windows bootstrap")
class LauncherTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        folder = tempfile.TemporaryDirectory()
        cls.addClassCleanup(folder.cleanup)
        cls.work = Path(folder.name)
        cls.identifier = uuid.uuid4().hex
        cls.registration = "Software\\DanmakuLite-Test-" + cls.identifier
        subprocess.run(["pwsh", "-NoProfile", "-File", ROOT / "scripts/build-launcher.ps1",
                        "-Output", cls.work / "bootstrap", "-TestId", cls.identifier], check=True)
        subprocess.run([CSC, "/nologo", "/target:winexe", "/out:" + str(cls.work / "probe.exe"),
                        ROOT / "tests/release/StartupProbe.cs"], check=True)

    def setUp(self):
        self.install = self.work / self._testMethodName
        self.install.mkdir()
        self.launcher = self.install / "DanmakuLite.exe"
        shutil.copyfile(self.work / "bootstrap/DanmakuLite.exe", self.launcher)
        self.old = self.install / "A/DanmakuLite.exe"
        self.new = self.install / "B/DanmakuLite.Avalonia.exe"
        for client in [self.old, self.new]:
            client.parent.mkdir()
            shutil.copyfile(self.work / "probe.exe", client)
        self.unknown = self.old.parent / "keep.txt"
        self.unknown.write_text("unrelated", encoding="ascii")
        self.key = winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, self.registration, 0, winreg.KEY_ALL_ACCESS)
        self.addCleanup(winreg.DeleteKey, winreg.HKEY_CURRENT_USER, self.registration)
        self.addCleanup(self.key.Close)
        for name, value in {
            "InstallLocation": str(self.install), "ActiveSlot": "A", "PendingSlot": "B",
            "VersionA": "1.2.3", "VersionB": "1.2.4", "DisplayVersion": "1.2.3",
            "ChannelA": "wpf-fdd", "ChannelB": "avalonia-scd"
        }.items():
            self.write(name, value)

    def write(self, name, value):
        winreg.SetValueEx(self.key, name, 0, winreg.REG_SZ, value)

    def run_launcher(self, mode, expected):
        (self.install / "scenario.txt").write_text(mode, encoding="ascii")
        subprocess.run([self.launcher], cwd=self.install, timeout=15, check=True)
        result = self.install / "result.txt"
        deadline = time.monotonic() + 5
        while (not result.exists() or not result.stat().st_size) and time.monotonic() < deadline:
            time.sleep(0.02)
        self.assertEqual(expected, result.read_text(encoding="ascii"))
        active = "B" if expected in ("ready", "normal") else "A"
        self.assertEqual(active, winreg.QueryValueEx(self.key, "ActiveSlot")[0])
        version = "1.2.4" if active == "B" else "1.2.3"
        self.assertEqual(version, winreg.QueryValueEx(self.key, "DisplayVersion")[0])
        for name in ["TrialSlot", "PendingSlot"]:
            with self.assertRaises(FileNotFoundError):
                winreg.QueryValueEx(self.key, name)
        self.assertTrue(self.unknown.exists())
        # An acknowledged child deliberately outlives the grace period. Wait for it to
        # release its executable before the temporary fixture directory is reclaimed.
        while time.monotonic() < deadline:
            try:
                with (self.new if active == "B" else self.old).open("r+b"):
                    return
            except PermissionError:
                time.sleep(0.03)
        self.fail("The startup probe did not release its executable")

    def test_ready_commits_and_retires_only_managed_files(self):
        self.run_launcher("ready", "ready")
        self.assertFalse(self.old.exists())
        self.assertTrue(self.new.exists())

    def test_exit_before_ready(self):
        self.run_launcher("exit", "--rollback")
        self.assertTrue(self.old.exists())
        self.assertFalse(self.new.exists())

    def test_timeout_restores_old_slot(self):
        self.run_launcher("hang", "--rollback")

    def test_crash_during_startup_grace_period(self):
        self.run_launcher("crash-after-ready", "--rollback")

    def test_missing_executable(self):
        self.new.unlink()
        self.run_launcher("missing", "--rollback")

    def test_interrupted_before_commit(self):
        self.write("TrialSlot", "B")
        self.run_launcher("interrupted", "--rollback")

    def test_interrupted_after_commit_repairs_display_version(self):
        self.write("TrialSlot", "B")
        self.write("ActiveSlot", "B")
        self.run_launcher("interrupted", "normal")

    def test_unknown_channel_cannot_start_an_arbitrary_target(self):
        self.write("ChannelB", "../unexpected")
        self.run_launcher("invalid", "--rollback")
