"""Exercise the production installer logic without touching real shortcuts, profiles or installations."""
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
import unittest
import uuid

from test_update_launcher import CSC, ROOT

if sys.platform == "win32":
    import winreg

NSIS = Path(os.environ.get("ProgramFiles(x86)", "")) / "NSIS/makensis.exe"
CHANNELS = ("wpf-fdd", "avalonia-fdd", "wpf-scd", "avalonia-scd")


@unittest.skipUnless(sys.platform == "win32", "Windows installers")
class InstallerTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        folder = tempfile.TemporaryDirectory()
        cls.addClassCleanup(folder.cleanup)
        cls.work = Path(folder.name)
        cls.identifier = uuid.uuid4().hex
        cls.registration = "Software\\DanmakuLite-Test-" + cls.identifier
        cls.bootstrap = cls.work / "bootstrap"
        cls.root = cls.work / "本地 测试"
        cls.install = cls.root / "App"
        cls.launcher = cls.install / "DanmakuLite.exe"
        cls.uninstall = cls.install / "Uninstall-DanmakuLite.exe"
        cls.shortcut = cls.root / "Menu/浮幕.lnk"
        subprocess.run(["pwsh", "-NoProfile", "-File", ROOT / "scripts/build-launcher.ps1",
                        "-Output", cls.bootstrap, "-TestId", cls.identifier], check=True)
        for channel in CHANNELS:
            payload = cls.work / channel
            payload.mkdir()
            client = "DanmakuLite.exe" if channel.startswith("wpf") else "DanmakuLite.Avalonia.exe"
            subprocess.run([CSC, "/nologo", "/target:winexe", "/out:" + str(payload / client),
                            ROOT / "tests/release/StartupProbe.cs"], check=True)
            (payload / "LICENSE").write_text(channel, encoding="ascii")
            subprocess.run([NSIS, "/WX", "/INPUTCHARSET", "UTF8", "/V2", f"/DTEST_ROOT={cls.root}",
                            f"/DBOOTSTRAP={cls.bootstrap}", f"/DPAYLOAD={payload}", f"/DCLIENT={client}",
                            f"/DCHANNEL={channel}", f"/DFLAVOR={channel}",
                            f"/DOUTPUT={cls.work / channel}.exe", ROOT / "installer/DanmakuLite.nsi"], check=True)

    def setUp(self):
        (self.root / "Menu").mkdir(parents=True)
        (self.root / "Desktop").mkdir()
        # NSIS extracts its self-removing copy into TEMP. Do not let simultaneous
        # installer runs choose the same ~nsu*.tmp directory in the user's profile.
        temporary = self.root / "Temp"
        temporary.mkdir()
        self.environment = dict(os.environ, TEMP=str(temporary), TMP=str(temporary))
        self.settings = self.root / "Data/DanmakuLite/settings.json"
        self.settings.parent.mkdir(parents=True)
        self.settings.write_bytes(b"keep")
        self.addCleanup(self.clean_install_tree)
        self.addCleanup(self.clear_key)

    def clean_install_tree(self):
        # The original uninstaller can exit before its temporary worker releases Un.exe.
        # Wait for that exact file in this fixture, never for any other NSIS process.
        deadline = time.monotonic() + 8
        while True:
            try:
                for worker in (self.root / "Temp").glob("~nsu*.tmp/Un.exe"):
                    if worker.exists():
                        with worker.open("r+b"):
                            pass
                shutil.rmtree(self.root)
                return
            except (PermissionError, FileNotFoundError):
                if not self.root.exists():
                    return
                if time.monotonic() >= deadline:
                    raise
                time.sleep(0.05)

    def clear_key(self):
        try:
            winreg.DeleteKey(winreg.HKEY_CURRENT_USER, self.registration)
        except FileNotFoundError:
            pass

    def read(self, name):
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, self.registration) as key:
            return winreg.QueryValueEx(key, name)[0]

    def setup_package(self, channel):
        subprocess.run([self.work / (channel + ".exe"), "/S"], timeout=20,
                       check=True, env=self.environment)
        self.assertTrue(self.shortcut.is_file())
        self.assertTrue(self.uninstall.is_file())
        self.assertEqual(self.install, Path(self.read("InstallLocation")))
        self.assertEqual(self.read("UpdateProtocol"), 1)

    def switch(self, channel, mode="ready"):
        active = self.read("ActiveSlot")
        self.setup_package(channel)
        pending = self.read("PendingSlot")
        self.assertNotEqual(pending, active)
        self.assertEqual(active, self.read("ActiveSlot"))
        self.assertEqual(channel, self.read("Channel" + pending))
        (self.install / "scenario.txt").write_text(mode, encoding="ascii")
        subprocess.run([self.launcher], timeout=12, check=True)
        expected = pending if mode == "ready" else active
        self.assertEqual(expected, self.read("ActiveSlot"))
        self.assertEqual(b"keep", self.settings.read_bytes())
        self.wait_for_exit(expected)

    def wait_for_exit(self, expected):
        deadline = time.monotonic() + 4
        while time.monotonic() < deadline:
            try:
                for client in (self.install / expected).glob("*.exe"):
                    with client.open("r+b"):
                        pass
                return
            except PermissionError:
                time.sleep(0.05)
        self.fail("The simulated client has not exited")

    def test_four_channels_share_one_install_and_silent_removal_keeps_data(self):
        self.setup_package("wpf-fdd")
        for channel in CHANNELS[1:] + CHANNELS[:1]:
            self.switch(channel)
            slot = self.read("ActiveSlot")
            self.assertEqual(channel, (self.install / slot / "LICENSE").read_text(encoding="ascii"))
        (self.install / "unrelated.txt").write_bytes(b"retain")
        subprocess.run([self.uninstall, "/S"], timeout=15, check=True, env=self.environment)
        deadline = time.monotonic() + 8
        while (self.uninstall.exists() or self.shortcut.exists()) and time.monotonic() < deadline:
            time.sleep(0.05)
        self.assertFalse(self.launcher.exists())
        self.assertFalse(self.shortcut.exists())
        self.assertEqual(b"retain", (self.install / "unrelated.txt").read_bytes())
        self.assertEqual(b"keep", self.settings.read_bytes())
        with self.assertRaises(FileNotFoundError):
            self.read("ActiveSlot")

    def test_silent_uninstall_does_not_force_exit_or_delete_a_running_client(self):
        self.setup_package("avalonia-scd")
        (self.install / "scenario.txt").write_text("tray", encoding="ascii")
        result = self.install / "result.txt"
        program = self.install / "A/DanmakuLite.Avalonia.exe"
        with subprocess.Popen([program, "--tray", self.identifier]) as client:
            try:
                deadline = time.monotonic() + 5
                while (not result.exists() or not result.stat().st_size) and time.monotonic() < deadline:
                    time.sleep(0.05)
                self.assertEqual("in tray", result.read_text(encoding="ascii"))
                # _?= runs the NSIS uninstaller synchronously. Keep the install directory unquoted.
                command = f'"{self.uninstall}" /S _?={self.install}'
                refused = subprocess.run(command, timeout=15, env=self.environment)
                self.assertEqual(32, refused.returncode)
                self.assertEqual("in tray", result.read_text(encoding="ascii"))
                self.assertIsNone(client.poll())
                self.assertTrue(program.is_file())
                self.assertTrue(self.shortcut.is_file())
                self.assertEqual("A", self.read("ActiveSlot"))
                self.assertEqual(b"keep", self.settings.read_bytes())
            finally:
                (self.install / "stop.txt").touch()
                client.wait(timeout=8)

    def test_unknown_standby_files_do_not_get_overwritten(self):
        self.setup_package("wpf-fdd")
        (self.install / "B").mkdir()
        extra = self.install / "B/not-from-the-installer.txt"
        extra.write_bytes(b"retain")
        (self.install / "scenario.txt").write_text("resume", encoding="ascii")
        result = subprocess.run([self.work / "avalonia-fdd.exe", "/S", "/UPDATE"], timeout=15, env=self.environment)
        self.assertEqual(32, result.returncode)
        resumed = self.install / "result.txt"
        deadline = time.monotonic() + 5
        while (not resumed.exists() or not resumed.stat().st_size) and time.monotonic() < deadline:
            time.sleep(0.05)
        self.assertEqual("normal", resumed.read_text(encoding="ascii"))
        self.wait_for_exit("A")
        self.assertEqual(b"retain", extra.read_bytes())
        self.assertEqual("A", self.read("ActiveSlot"))
        self.assertTrue((self.install / "A/DanmakuLite.exe").is_file())
        self.assertEqual(b"keep", self.settings.read_bytes())

    def test_upgrade_from_single_file_rolls_back_if_first_launch_fails(self):
        self.install.mkdir()
        shutil.copyfile(self.work / "wpf-fdd/DanmakuLite.exe", self.launcher)
        with winreg.CreateKey(winreg.HKEY_CURRENT_USER, self.registration) as key:
            winreg.SetValueEx(key, "InstallLocation", 0, winreg.REG_SZ, str(self.install))
            winreg.SetValueEx(key, "DisplayVersion", 0, winreg.REG_SZ, "1.2.3")
        self.setup_package("avalonia-scd")
        self.assertEqual("A", self.read("ActiveSlot"))
        (self.install / "scenario.txt").write_text("exit", encoding="ascii")
        subprocess.run([self.launcher], timeout=12, check=True)
        self.assertEqual("A", self.read("ActiveSlot"))
        self.wait_for_exit("A")
        self.assertEqual("--rollback", (self.install / "result.txt").read_text(encoding="ascii"))
        self.assertEqual("1.2.3", self.read("DisplayVersion"))
        self.assertEqual((self.install / "A/DanmakuLite.exe").read_bytes(),
                         (self.work / "wpf-fdd/DanmakuLite.exe").read_bytes())
        self.assertEqual(b"keep", self.settings.read_bytes())
