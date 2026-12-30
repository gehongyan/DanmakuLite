"""Offline release checks. No SDK, credentials or network required."""

import base64
import hashlib
import json
from pathlib import Path
import runpy
import tempfile
import unittest


SCRIPT = runpy.run_path(str(Path(__file__).resolve().parents[2] / "scripts" / "publish-oss.py"))
LATEST = SCRIPT["MANIFEST"]
SETUP = SCRIPT["PREFIX"] + "DanmakuLite-0.2.0-win-x64-Setup.exe"


class PublishTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.directory = Path(temp.name)
        self.setup = b"installer"
        self.manifest = json.dumps({
            "version": "0.2.0", "size": len(self.setup),
            "sha256": hashlib.sha256(self.setup).hexdigest(),
            "signature": base64.b64encode(bytes(64)).decode(),
        }).encode()
        (self.directory / Path(SETUP).name).write_bytes(self.setup)
        (self.directory / "latest.json").write_bytes(self.manifest)
        self.objects = {}
        self.operations = []

    def put(self, key, data, headers):
        if key != LATEST:
            self.assertEqual("true", headers["x-oss-forbid-overwrite"])
            self.assertIn("immutable", headers["Cache-Control"])
        else:
            self.assertEqual(LATEST, key)
            self.assertIn("no-cache", headers["Cache-Control"])
        self.operations.append(("put", key))
        self.objects[key] = data

    def verify(self, key, data):
        self.operations.append(("verify", key))
        self.assertEqual(self.objects[key], data)

    def publish(self, verify=None, tag="v0.2.0"):
        SCRIPT["publish"](tag, self.directory, lambda key, _: self.objects.get(key), self.put, verify or self.verify)

    def create_channels(self):
        data = json.loads(self.manifest)
        item = {k: data[k] for k in ("size", "signature", "sha256")}
        data["variants"] = {channel: dict(item) for channel in SCRIPT["VARIANTS"]}
        for channel, package in (("wpf-fdd", data), *data["variants"].items()):
            if channel != "wpf-fdd":
                (self.directory / f"DanmakuLite-0.2.0-{channel}-win-x64-Setup.exe").write_bytes(self.setup)
            content = b"patch"
            package["deltas"] = [dict(item, size=len(content), sha256=hashlib.sha256(content).hexdigest(),
                                      **{"from": "0.1.9"})]
            (self.directory / f"DanmakuLite-0.2.0-{channel}-from-0.1.9-win-x64.dldelta").write_bytes(content)
        self.save(data)
        return data

    def save(self, data):
        self.manifest = json.dumps(data).encode()
        (self.directory / "latest.json").write_bytes(self.manifest)

    def test_all_files_verified_before_advancing_pointer(self):
        self.create_channels()
        self.publish()
        self.assertEqual(9, len(self.objects))
        self.assertEqual([("put", LATEST), ("verify", LATEST)], self.operations[-2:])
        self.assertEqual(8, len([key for op, key in self.operations[:-2] if op == "verify"]))
        self.operations.clear()
        self.publish()
        self.assertEqual(9, len(self.operations))
        self.assertTrue(all(op == "verify" for op, _ in self.operations))

    def test_last_patch_unreachable_preserves_pointer_and_retry_resumes(self):
        self.create_channels()
        previous = b'{"version":"0.1.9"}'
        self.objects[LATEST] = previous

        def missing(key, content):
            if "avalonia-scd-from" in key:
                raise IOError("Last object is unavailable")
            self.verify(key, content)

        with self.assertRaises(IOError):
            self.publish(verify=missing)
        self.assertEqual(previous, self.objects[LATEST])
        self.operations.clear()
        self.publish()
        self.assertEqual([LATEST], [key for op, key in self.operations if op == "put"])

    def test_reject_invalid_patch_or_variant_before_first_upload(self):
        for source in ("0.2.0", "0.3.0", "../0.1.9", "0.1.09", None):
            data = self.create_channels()
            data["variants"]["avalonia-fdd"]["deltas"][0]["from"] = source
            self.save(data)
            with self.assertRaises(ValueError):
                self.publish()
        for change in ("missing", "duplicate", "hash", "size"):
            data = self.create_channels()
            deltas = data["variants"]["wpf-scd"]["deltas"]
            if change == "missing":
                del data["variants"]["avalonia-fdd"]
            elif change == "duplicate":
                deltas.append(deltas[0])
            elif change == "hash":
                deltas[0]["sha256"] = "0" * 64
            else:
                deltas[0]["size"] = True
            self.save(data)
            with self.assertRaises(ValueError):
                self.publish()
        self.assertFalse(self.operations)

    def test_first_release_and_identical_retry(self):
        self.publish()
        self.assertEqual([("put", SETUP), ("verify", SETUP), ("put", LATEST), ("verify", LATEST)], self.operations)
        self.operations.clear()
        self.publish()
        self.assertEqual([("verify", SETUP), ("verify", LATEST)], self.operations)

    def test_failed_public_read_preserves_channel(self):
        def failed_read(key, data):
            raise IOError("Simulated public download failure")

        self.objects[LATEST] = b'{"version":"0.1.9"}'
        with self.assertRaises(IOError):
            self.publish(verify=failed_read)
        self.assertEqual(b'{"version":"0.1.9"}', self.objects[LATEST])
        self.publish()
        self.assertEqual(self.manifest, self.objects[LATEST])

    def test_downgrade_during_upload_is_refused(self):
        def newer_release(key, data):
            self.objects[LATEST] = b'{"version":"0.10.0"}'

        with self.assertRaises(ValueError):
            self.publish(verify=newer_release)
        self.assertNotIn(("put", LATEST), self.operations)

    def test_conflicts_are_not_overwritten(self):
        for existing in [{SETUP: b"other"}, {LATEST: b'{"version":"0.2.0"}'}, {LATEST: b'{"version":"0.3.0"}'}]:
            self.objects = existing
            with self.assertRaises(ValueError):
                self.publish()
        self.assertFalse(self.operations)

    def test_bad_tag_or_package_is_not_uploaded(self):
        for tag in ["0.2.0", "v0.02.0", "v0.2.0-alpha", "v0.2.0/../latest", "v0.2.65536"]:
            with self.assertRaises(ValueError):
                self.publish(tag=tag)
        (self.directory / Path(SETUP).name).write_bytes(b"modified!")
        with self.assertRaises(ValueError):
            self.publish()
        self.assertFalse(self.operations)
