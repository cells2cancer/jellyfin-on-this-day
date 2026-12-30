"""Downloads another plugin from its catalog, the way Jellyfin would, into a test server's plugins folder.

Usage: get_plugin.py <manifest url> <plugin name> <server version, e.g. 12.0.0.0> <plugins folder>
Used to try On This Day next to plugins people commonly run with it.
"""
import hashlib
import io
import json
import os
import sys
import urllib.request
import zipfile

manifest_url, wanted_name, server_version, plugins_dir = sys.argv[1:5]


def numbers(text):
    return tuple(int(part) for part in text.split("."))


def fetch(url):
    request = urllib.request.Request(url, headers={"User-Agent": "on-this-day-tests"})
    with urllib.request.urlopen(request, timeout=120) as response:
        return response.read()


manifest = json.loads(fetch(manifest_url))
plugin = next(p for p in manifest if p["name"].lower() == wanted_name.lower())
fitting = [v for v in plugin["versions"] if numbers(v["targetAbi"]) <= numbers(server_version)]
if not fitting:
    sys.exit(f"No {wanted_name} version fits Jellyfin {server_version}")
# Newest plugin version first; among equals, the one built for the newest Jellyfin that still fits.
chosen = max(fitting, key=lambda v: (numbers(v["version"]), numbers(v["targetAbi"])))
archive = fetch(chosen["sourceUrl"])
checksum = hashlib.md5(archive).hexdigest()
if chosen.get("checksum") and chosen["checksum"].lower() != checksum:
    sys.exit(f"{wanted_name}: the download does not match its checksum")
target = os.path.join(plugins_dir, f"{plugin['name']}_{chosen['version']}")
os.makedirs(target, exist_ok=True)
with zipfile.ZipFile(io.BytesIO(archive)) as bundle:
    for member in bundle.namelist():
        # Keep every file inside the plugin's own folder.
        destination = os.path.realpath(os.path.join(target, member))
        if not destination.startswith(os.path.realpath(target) + os.sep):
            sys.exit(f"{wanted_name}: unexpected path in the download: {member}")
    bundle.extractall(target)
print(f"{plugin['name']} {chosen['version']} (for Jellyfin {chosen['targetAbi']}) -> {target}")
