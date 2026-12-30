"""Turns on KefinTweaks on the test server through the JavaScript Injector plugin, the way its setup guide does.

Usage: kefintweaks_setup.py expected.json.session
"""
import json
import sys
import urllib.request

session = json.load(open(sys.argv[1], encoding="utf-8"))
BASE = session["base"]
INJECTOR_ID = "f5a34f7b-2e8a-4e6a-a722-3a216a81b374"
ROOT = "https://cdn.jsdelivr.net/gh/ranaldsgift/KefinTweaks@latest/"
AUTH = f'MediaBrowser Client="otd-check", Device="ci", DeviceId="otd-check-1", Version="1.0", Token="{session["token"]}"'


def call(method, url, body=None):
    data = json.dumps(body).encode("utf-8") if body is not None else None
    headers = {"Authorization": AUTH}
    if data is not None:
        headers["Content-Type"] = "application/json"
    request = urllib.request.Request(url, data=data, method=method, headers=headers)
    with urllib.request.urlopen(request, timeout=120) as response:
        payload = response.read()
    return json.loads(payload) if payload else None


def fetch_text(url):
    request = urllib.request.Request(url, headers={"User-Agent": "on-this-day-tests"})
    with urllib.request.urlopen(request, timeout=120) as response:
        return response.read().decode("utf-8")


plugins = {p["Name"]: (p["Version"], p["Status"]) for p in call("GET", BASE + "/Plugins")}
print("Plugins on the test server:", plugins)

defaults = fetch_text(ROOT + "kefinTweaks-default-config.js")
config_script = (
    "// KefinTweaks Configuration\n"
    + defaults
    + "\nwindow.KefinTweaksConfig = Object.assign({}, window.KefinTweaksDefaultConfig, { kefinTweaksRoot: "
    + json.dumps(ROOT)
    + " });\n"
)
loader_script = (
    "(function () {\n"
    "  const script = document.createElement('script');\n"
    "  script.src = " + json.dumps(ROOT + "injector.js") + ";\n"
    "  script.async = true;\n"
    "  document.head.appendChild(script);\n"
    "})();\n"
)

config = call("GET", f"{BASE}/Plugins/{INJECTOR_ID}/Configuration")
config["CustomJavaScripts"] = [
    {"Name": "KefinTweaks-Config", "Script": config_script, "Enabled": True, "RequiresAuthentication": False},
    {"Name": "KefinTweaks-Injector", "Script": loader_script, "Enabled": True, "RequiresAuthentication": False},
]
call("POST", f"{BASE}/Plugins/{INJECTOR_ID}/Configuration", body=config)
print("KefinTweaks scripts saved in JavaScript Injector")

page = fetch_text(BASE + "/web/index.html")
tags = [line.strip() for line in page.replace("<script", "\n<script").splitlines() if "<script" in line and ("OnThisDay" in line or "JavaScriptInjector" in line)]
print("Script tags the page now carries:")
for tag in tags:
    print("  ", tag[:200])
