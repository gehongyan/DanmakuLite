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
        if key == SETUP:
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
