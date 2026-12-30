"""Publish the exact files from a stable GitHub Release. No bucket listing or ACL changes."""
import argparse
import base64
import hashlib
from http.client import HTTPSConnection
import json
import os
from pathlib import Path
import re

BUCKET = "gexiaohe"
REGION = "cn-beijing"
HOST = f"oss-{REGION}.aliyuncs.com"
PREFIX = "danmaku-lite/updates/windows/x64/release/"
MANIFEST = PREFIX + "latest.json"
MAX_MANIFEST = 16 * 1024
MAX_SETUP = 32 * 1024 * 1024
MAX_VARIANT = 128 * 1024 * 1024
VARIANTS = ("wpf-scd", "avalonia-fdd", "avalonia-scd")


def version(value):
    if not isinstance(value, str) or not re.fullmatch(r"[0-9]{1,5}(\.[0-9]{1,5}){2}", value):
        raise ValueError("Expected a stable X.Y.Z version")
    parts = tuple(map(int, value.split(".")))
    if max(parts) > 65535 or value != ".".join(map(str, parts)):
        raise ValueError("Invalid Windows version")
    return parts


def verify_public(key, expected):
    connection = HTTPSConnection(f"{BUCKET}.{HOST}", timeout=30)
    try:
        connection.request("GET", "/" + key, headers={"Cache-Control": "no-cache"})
        response = connection.getresponse()
        if response.status != 200 or response.read(len(expected) + 1) != expected:
            raise RuntimeError(f"Public read-back failed for {key} (HTTP {response.status})")
    finally:
        connection.close()


def unique_fields(pairs):
    result = dict(pairs)
    if len(pairs) != len(result):
        raise ValueError("Duplicate fields in the release manifest")
    return result


def release_files(data, target):
    """The .NET verifier checks signatures. Never take paths or URLs from the manifest."""
    variants = data.get("variants", {})
    if "variants" in data and (not isinstance(variants, dict) or set(variants) != set(VARIANTS)):
        raise ValueError("Incomplete set of channel installers")
    for channel, package in (("wpf-fdd", data), *variants.items()):
        suffix = "" if channel == "wpf-fdd" else "-" + channel
        limit = MAX_SETUP if not suffix else MAX_VARIANT
        name = f"DanmakuLite-{target}{suffix}-win-x64-Setup.exe"
        yield name, package, limit
        patches = package.get("deltas", [])
        if not isinstance(patches, list) or len(patches) > 3:
            raise ValueError("Unexpected number of patches")
        sources = set()
        for patch in patches:
            source = patch.get("from") if isinstance(patch, dict) else None
            if version(source) >= version(target) or source in sources:
                raise ValueError("Invalid patch source")
            sources.add(source)
            name = f"DanmakuLite-{target}-{channel}-from-{source}-win-x64.dldelta"
            yield name, patch, (package["size"] * 7 - 1) // 10


def verified_bytes(directory, name, item, limit):
    path = directory / name
    if (not isinstance(item, dict) or type(item.get("size")) is not int
            or not 0 < item["size"] <= limit or path.stat().st_size != item["size"]
            or not isinstance(item.get("signature"), str)
            or len(base64.b64decode(item["signature"], validate=True)) != 64):
        raise ValueError(f"Invalid file metadata for {name}")
    content = path.read_bytes()
    if len(content) != item["size"] or hashlib.sha256(content).hexdigest() != item.get("sha256"):
        raise ValueError(f"Release file changed: {name}")
    return content


def publish(tag, directory, read, put, verify=verify_public):
    if not tag.startswith("v"):
        raise ValueError("Expected a vX.Y.Z tag")
    release = version(tag[1:])
    manifest = (directory / "latest.json").read_bytes()
    if len(manifest) > MAX_MANIFEST:
        raise ValueError("Manifest size exceeds limit")
    data = json.loads(manifest, object_pairs_hook=unique_fields)
    if not isinstance(data, dict) or data.get("version") != tag[1:]:
        raise ValueError("Manifest and tag do not match")
    files = []
    for entry in release_files(data, tag[1:]):
        verified_bytes(directory, *entry)
        files.append(entry)

    def current_manifest():
        previous = read(MANIFEST, MAX_MANIFEST)
        if previous is not None:
            old = version(json.loads(previous, object_pairs_hook=unique_fields)["version"])
            if old > release:
                raise ValueError("Refusing to downgrade the OSS channel")
            if old == release and previous != manifest:
                raise ValueError("This release already has a different manifest")
        return previous

    current_manifest()
    for name, item, limit in files:
        key = PREFIX + name
        content = verified_bytes(directory, name, item, limit)
        existing = read(key, limit)
        if existing is None:
            put(key, content, headers={
                "Content-Type": "application/octet-stream",
                "Cache-Control": "public, max-age=31536000, immutable",
                "x-oss-forbid-overwrite": "true",
            })
        elif existing != content:
            raise ValueError(f"Conflicting object for this release: {name}")
        del existing
        verify(key, content)
        del content

    # Release jobs are serialized. Check again after the public download before moving latest.
    previous = current_manifest()
    if previous != manifest:
        headers = {"Content-Type": "application/json", "Cache-Control": "no-cache, must-revalidate"}
        if previous is None:
            headers["x-oss-forbid-overwrite"] = "true"
        put(MANIFEST, manifest, headers=headers)
    verify(MANIFEST, manifest)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("tag", help="vX.Y.Z")
    parser.add_argument("--artifacts", type=Path, default=Path("artifacts"))
    args = parser.parse_args()
    access = os.environ.get("OSS_ACCESS_KEY_ID")
    secret = os.environ.get("OSS_ACCESS_KEY_SECRET")
    if not access or not secret:
        parser.error("OSS_ACCESS_KEY_ID and OSS_ACCESS_KEY_SECRET are required")

    import oss2

    bucket = oss2.Bucket(oss2.AuthV4(access, secret), "https://" + HOST, BUCKET, region=REGION)

    def read(key, limit):
        try:
            result = bucket.get_object(key)
        except oss2.exceptions.NoSuchKey:
            return None
        if result.content_length is None or result.content_length > limit:
            raise ValueError(f"Unexpected object size for {key}")
        content = result.read()
        if len(content) != result.content_length:
            raise ValueError(f"Incomplete response for {key}")
        return content

    try:
        publish(args.tag, args.artifacts, read, bucket.put_object)
        print(f"Verified https://{BUCKET}.{HOST}/{MANIFEST} ({args.tag})")
    except oss2.exceptions.OssError as error:
        # Avoid logging request headers, signatures or response bodies.
        raise SystemExit(f"OSS {type(error).__name__} (HTTP {error.status})") from None


if __name__ == "__main__":
    main()
