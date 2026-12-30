"""Sets up the test Jellyfin server and checks what the plugin does on it.

Usage: check.py http://localhost:8096 expected.json   (run with TZ set to the server's time zone)
"""
import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request

BASE = sys.argv[1].rstrip("/")
EXPECTED = json.load(open(sys.argv[2], encoding="utf-8"))
PLUGIN_ID = "b7c3f2a4-5d1e-4c8b-9a6f-2e0d7c41a9b5"
USER = "tester"
PASSWORD = "only-for-this-throwaway-test-server"
CLIENT = 'MediaBrowser Client="otd-check", Device="ci", DeviceId="otd-check-1", Version="1.0"'

token = None
failures = []


def call(method, path, body=None, auth=True, headers=None, raw=False, expect=None):
    url = BASE + path
    data = None
    request_headers = {"Authorization": CLIENT + (f', Token="{token}"' if auth and token else "")}
    if body is not None:
        data = json.dumps(body).encode("utf-8")
        request_headers["Content-Type"] = "application/json"
    request_headers.update(headers or {})
    request = urllib.request.Request(url, data=data, method=method, headers=request_headers)
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            payload = response.read()
            status = response.status
            response_headers = dict(response.headers.items())
    except urllib.error.HTTPError as error:
        payload = error.read()
        status = error.code
        response_headers = dict(error.headers.items())
    if expect is not None and status != expect:
        raise RuntimeError(f"{method} {path} gave {status}, expected {expect}: {payload[:400]!r}")
    if raw:
        return status, response_headers, payload
    if status >= 400:
        raise RuntimeError(f"{method} {path} gave {status}: {payload[:400]!r}")
    return json.loads(payload) if payload else None


def check(condition, message):
    print(("  ok    " if condition else "  FAIL  ") + message)
    if not condition:
        failures.append(message)


def wait_for(description, probe, seconds=180, every=2):
    deadline = time.time() + seconds
    last = None
    while time.time() < deadline:
        try:
            last = probe()
            if last:
                return last
        except Exception as error:  # the server may still be starting
            last = error
        time.sleep(every)
    raise RuntimeError(f"Timed out waiting for {description}; last result: {last!r}")


def eventually(probe, seconds=40, every=2):
    deadline = time.time() + seconds
    while time.time() < deadline:
        try:
            if probe():
                return True
        except Exception:
            pass
        time.sleep(every)
    return False


def names_of(items):
    return [item.get("Name") or "" for item in items]


def find_collection(user_id, title="On This Day"):
    result = call("GET", f"/Items?userId={user_id}&Recursive=true&IncludeItemTypes=BoxSet")
    for item in result.get("Items", []):
        if item.get("Name") == title:
            return item
    return None


def plugin_config():
    return call("GET", f"/Plugins/{PLUGIN_ID}/Configuration")


def save_plugin_config(config):
    call("POST", f"/Plugins/{PLUGIN_ID}/Configuration", body=config, raw=True, expect=204)


def main():
    global token

    print("Waiting for the server")
    info = wait_for("the server to answer", lambda: call("GET", "/System/Info/Public", auth=False))
    print("  Jellyfin", info.get("Version"))

    print("Setup wizard")
    wait_for("the wizard", lambda: call("GET", "/Startup/User", auth=False))
    call("POST", "/Startup/Configuration", auth=False, raw=True,
         body={"ServerName": "otd-test", "UICulture": "en-US", "MetadataCountryCode": "US", "PreferredMetadataLanguage": "en"})
    call("POST", "/Startup/User", auth=False, raw=True, body={"Name": USER, "Password": PASSWORD})
    call("POST", "/Startup/RemoteAccess", auth=False, raw=True, body={"EnableRemoteAccess": True})
    call("POST", "/Startup/Complete", auth=False, raw=True)

    session = wait_for("sign-in", lambda: call("POST", "/Users/AuthenticateByName", auth=False,
                                                 body={"Username": USER, "Pw": PASSWORD}))
    token = session["AccessToken"]
    user_id = session["User"]["Id"]

    plugins = call("GET", "/Plugins")
    ours = [p for p in plugins if p.get("Name") == "On This Day"]
    check(len(ours) == 1 and ours[0].get("Status") == "Active", f"the plugin is loaded and active ({ours[0].get('Status') if ours else 'missing'})")
    if not ours:
        raise RuntimeError("The plugin did not load")

    status, _, _ = call("GET", "/OnThisDay/Today", auth=False, raw=True)
    check(status == 401, f"today's list needs a signed-in user (got {status} without one)")

    print("Libraries")
    # Nothing is looked up online: the sample titles are made up and all their details come from the files here.
    offline = [{"Type": kind, "MetadataFetchers": [], "MetadataFetcherOrder": [], "ImageFetchers": [], "ImageFetcherOrder": []}
               for kind in ("Movie", "Series", "Season", "Episode")]
    # Own videos get their picture from a frame of the video, which needs no internet either.
    frames_only = [{"Type": "Movie", "MetadataFetchers": [], "MetadataFetcherOrder": [],
                    "ImageFetchers": ["Screen Grabber"], "ImageFetcherOrder": ["Screen Grabber"]}]
    libraries = (
        ("Movies", "movies", "/media/movies", offline),
        ("Shows", "tvshows", "/media/shows", offline),
        ("Home Videos", "homevideos", "/media/home", []),
        ("Family Tapes", "movies", "/media/tapes", frames_only),
    )
    for name, kind, path, type_options in libraries:
        query = urllib.parse.urlencode({"name": name, "collectionType": kind, "paths": path, "refreshLibrary": "false"})
        call("POST", "/Library/VirtualFolders?" + query, raw=True, expect=204,
             body={"LibraryOptions": {"PathInfos": [{"Path": path}], "TypeOptions": type_options, "EnableRealtimeMonitor": False}})
    call("POST", "/Library/Refresh", raw=True)

    def scanned():
        result = call("GET", f"/Items?userId={user_id}&Recursive=true&IncludeItemTypes=Movie,Episode,Video&Limit=200")
        items = result.get("Items", [])
        if len(items) < EXPECTED["video_files"]:
            return None
        tasks = call("GET", "/ScheduledTasks")
        if any(task.get("Key") == "RefreshLibrary" and task.get("State") != "Idle" for task in tasks):
            return None
        # The recording date inside "Beach trip" is read by a later step of the scan.
        beach = [item for item in items if "Beach trip" in (item.get("Name") or "")]
        if not beach or not beach[0].get("PremiereDate"):
            return None
        return items

    items = wait_for("the library scan", scanned, seconds=300, every=3)
    print(f"  {len(items)} videos scanned")

    def pictures_ready():
        result = call("GET", f"/Items?userId={user_id}&Recursive=true&IncludeItemTypes=Movie,Episode,Video&Limit=200")
        named = {item.get("Name") or "": item for item in result.get("Items", [])}
        return all((named.get(name) or {}).get("ImageTags", {}).get("Primary") for name in named if "Beach trip" in name or "Phone clip" in name or "Lake house" in name)

    if not eventually(pictures_ready, seconds=120, every=3):
        print("  note: the server did not make pictures for the home videos; the row will show placeholders for them")

    print("Today's list")
    # A refresh looks at every library again, now that the scan is over.
    call("POST", "/OnThisDay/Refresh")
    today = call("GET", "/OnThisDay/Today")
    check(today["SeparateRows"] is True, "TV shows, movies and home videos get a row each by default")
    check(today.get("Position") == "AfterContinueWatching", f"the rows go after Continue Watching by default (got {today.get('Position')})")
    rows = {}
    for entry in today["Items"]:
        rows.setdefault(entry["Row"], []).append(entry)
    kinds = {row: sorted({entry["Kind"] for entry in entries}) for row, entries in rows.items()}
    print("   ", {row: [entry["Year"] for entry in entries] for row, entries in rows.items()})
    check(kinds == {"tv": ["Episode", "Series"], "movies": ["Movie"], "home": ["HomeVideo"]}, f"each title is in the right row ({kinds})")
    check(all([e["Year"] for e in entries] == sorted((e["Year"] for e in entries), reverse=True) for entries in rows.values()),
          "each row runs from the most recent year to the oldest")

    # The checks below look at the whole list in one piece.
    config = plugin_config()
    config["SeparateRows"] = False
    save_plugin_config(config)
    today = call("GET", "/OnThisDay/Today")
    check(today["SeparateRows"] is False, "one combined row can be chosen instead")
    check(today["Date"] == EXPECTED["today"], f"the server's date is {EXPECTED['today']} (plugin says {today['Date']})")
    check(today["Enabled"] is True, "the home row is on by default")
    ids = [entry["Id"] for entry in today["Items"]]
    listed = call("GET", f"/Items?userId={user_id}&Ids={','.join(ids)}") if ids else {"Items": []}
    by_id = {item["Id"].replace("-", "").lower(): item for item in listed.get("Items", [])}
    got = []
    for entry in today["Items"]:
        item = by_id.get(entry["Id"].lower(), {})
        got.append({"name": item.get("Name", "?"), "year": entry["Year"], "kind": entry["Kind"], "label": entry["Label"], "years_ago": entry["YearsAgo"]})
    for row in got:
        print("   ", row)

    this_year = int(EXPECTED["today"][:4])
    check(len(got) == len(EXPECTED["expected"]), f"{len(EXPECTED['expected'])} titles found (got {len(got)})")
    for position, wanted in enumerate(EXPECTED["expected"]):
        row = got[position] if position < len(got) else None
        fine = (row is not None and wanted["match"] in row["name"] and row["year"] == wanted["year"]
                and row["kind"] == wanted["kind"] and row["years_ago"] == this_year - wanted["year"])
        check(fine, f"#{position + 1} is \"{wanted['match']}\" from {wanted['year']} ({wanted['kind']})")
    for unwanted in EXPECTED["not_expected"]:
        check(not any(unwanted in row["name"] for row in got), f"\"{unwanted}\" is left out")
    check(all(row["label"].endswith("years ago") or row["label"] == "1 year ago" for row in got), "every title has a \"years ago\" label")

    print("Collection")
    status = call("POST", "/OnThisDay/Refresh")
    check(status["Count"] == len(EXPECTED["expected"]), f"refresh reports {len(EXPECTED['expected'])} titles (got {status['Count']})")
    collection = wait_for("the collection", lambda: find_collection(user_id), seconds=60)
    children = call("GET", f"/Items?userId={user_id}&ParentId={collection['Id']}")
    child_names = names_of(children.get("Items", []))
    print("   ", sorted(child_names))
    check(len(child_names) == len(EXPECTED["expected"]), f"the collection holds {len(EXPECTED['expected'])} titles (got {len(child_names)})")
    for wanted in EXPECTED["expected"]:
        check(any(wanted["match"] in name for name in child_names), f"the collection has \"{wanted['match']}\"")
    today = call("GET", "/OnThisDay/Today")
    check((today.get("CollectionId") or "").lower() == collection["Id"].replace("-", "").lower(), "the home row links to the collection")

    first_id = collection["Id"]
    call("POST", "/OnThisDay/Refresh")
    again = find_collection(user_id)
    check(again is not None and again["Id"] == first_id, "refreshing again keeps the same collection")
    all_named = [item for item in call("GET", f"/Items?userId={user_id}&Recursive=true&IncludeItemTypes=BoxSet").get("Items", []) if item.get("Name") == "On This Day"]
    check(len(all_named) == 1, f"there is exactly one On This Day collection (got {len(all_named)})")

    tasks = call("GET", "/ScheduledTasks")
    check(any(task.get("Key") == "OnThisDayRefresh" for task in tasks), "the scheduled task is listed")

    print("Settings")
    settings_status = call("GET", "/OnThisDay/Status")
    modes = {library["Name"]: library["Mode"] for library in settings_status["Libraries"]}
    print("   ", modes)
    check(modes.get("Movies") == "Normal" and modes.get("Shows") == "Normal" and modes.get("Home Videos") == "HomeVideos",
          "libraries are sorted into movies/shows and own videos by their type")
    check(modes.get("Family Tapes") == "HomeVideos", "a Movies library where nothing was identified online is treated as own videos")
    check("Collections" not in modes, "the Collections library is not treated as a video library")

    config = plugin_config()
    config["EnableCollection"] = False
    save_plugin_config(config)
    call("POST", "/OnThisDay/Refresh")
    check(eventually(lambda: find_collection(user_id) is None), "turning the collection off removes it")
    remaining = call("GET", f"/Items?userId={user_id}&Recursive=true&IncludeItemTypes=Movie,Episode,Video&Limit=200").get("Items", [])
    check(len(remaining) == EXPECTED["video_files"], f"all {EXPECTED['video_files']} videos are still in the library afterwards (got {len(remaining)})")

    config = plugin_config()
    config["EnableCollection"] = True
    save_plugin_config(config)
    call("POST", "/OnThisDay/Refresh")
    check(eventually(lambda: find_collection(user_id) is not None), "turning the collection back on makes it again")

    server = call("GET", "/System/Configuration")
    server["EnableGroupingMoviesIntoCollections"] = True
    call("POST", "/System/Configuration", body=server, raw=True, expect=204)
    status = call("POST", "/OnThisDay/Refresh")
    check(status["GroupingIntoCollectionsOn"] is True and eventually(lambda: find_collection(user_id) is None),
          "no collection is kept while Jellyfin groups movies into collections")
    server["EnableGroupingMoviesIntoCollections"] = False
    call("POST", "/System/Configuration", body=server, raw=True, expect=204)
    call("POST", "/OnThisDay/Refresh")
    check(eventually(lambda: find_collection(user_id) is not None), "the collection comes back when grouping is turned off")

    config = plugin_config()
    config["IncludeHomeVideos"] = False
    config["NewestFirst"] = False
    save_plugin_config(config)
    today = call("GET", "/OnThisDay/Today")
    years = [entry["Year"] for entry in today["Items"]]
    check(years == [1996, 1996, 2004], f"with home videos off and oldest first, the years are 1996, 1996, 2004 (got {years})")

    config = plugin_config()
    config["IncludeHomeVideos"] = True
    config["NewestFirst"] = True
    home_id = [library["Id"] for library in settings_status["Libraries"] if library["Name"] == "Home Videos"][0]
    config["Libraries"] = [{"LibraryId": home_id, "Mode": "Skip"}]
    save_plugin_config(config)
    today = call("GET", "/OnThisDay/Today")
    left_years = sorted(entry["Year"] for entry in today["Items"])
    check(left_years == [1992, 1996, 1996, 2004], f"a library set to be left out is left out (years now {left_years})")
    config = plugin_config()
    config["Libraries"] = []
    save_plugin_config(config)
    today = call("GET", "/OnThisDay/Today")
    check(len(today["Items"]) == len(EXPECTED["expected"]), "resetting the settings brings every title back")
    call("POST", "/OnThisDay/Refresh")

    config = plugin_config()
    config["SeparateRows"] = True
    config["MaxRowItems"] = 1
    save_plugin_config(config)
    today = call("GET", "/OnThisDay/Today")
    check(sorted(entry["Row"] for entry in today["Items"]) == ["home", "movies", "tv"], "the limit on titles applies to each row, not to all of them together")
    config = plugin_config()
    config["MaxRowItems"] = 50
    save_plugin_config(config)

    for chosen, wanted in (("Top", "Top"), ("AfterMyMedia", "AfterMyMedia"), ("somewhere else", "AfterContinueWatching")):
        config = plugin_config()
        config["RowPosition"] = chosen
        save_plugin_config(config)
        got_position = call("GET", "/OnThisDay/Today").get("Position")
        check(got_position == wanted, f"with the place set to \"{chosen}\", the home screen is told {wanted} (got {got_position})")
    config = plugin_config()
    config["RowPosition"] = "AfterContinueWatching"
    save_plugin_config(config)

    print("Home row script")
    status, headers, script = call("GET", "/OnThisDay/ClientScript", auth=False, raw=True)
    check(status == 200 and b"onThisDaySection" in script, "the row script is served")
    check(b"onThisDayArrows" in script and b"AfterContinueWatching" in script, "the row script has its own arrows and knows where the rows go")
    for path in ("/web/index.html", "/web/"):
        status, headers, page = call("GET", path, auth=False, raw=True,
                                     headers={"Accept-Encoding": "gzip, br", "If-None-Match": '"stale"', "If-Modified-Since": "Wed, 01 Jan 2031 00:00:00 GMT"})
        text = page.decode("utf-8", "replace")
        check(status == 200 and text.count('data-plugin="OnThisDay"') == 1 and "</body>" in text,
              f"{path} carries the row script once (status {status}, {len(page)} bytes)")
        lowered = {key.lower(): value for key, value in headers.items()}
        # Another plugin that also rewrites the page may add its own tag for the rewritten page; that is fine.
        own_tag_only = "etag" not in lowered or os.environ.get("WITH_OTHER_PLUGINS") == "1"
        check(own_tag_only and int(lowered.get("content-length", len(page))) == len(page), f"{path} is sent whole and can't be kept by the browser as the old page")
    status, _, other = call("GET", "/web/main.jellyfin.bundle.js", auth=False, raw=True)
    check(b'data-plugin="OnThisDay"' not in other, "other files are sent untouched")

    config = plugin_config()
    config["EnableHomeRow"] = False
    save_plugin_config(config)
    status, _, page = call("GET", "/web/index.html", auth=False, raw=True)
    check(status == 200 and b'data-plugin="OnThisDay"' not in page, "with the row turned off, the page is sent exactly as Jellyfin has it")
    config = plugin_config()
    config["EnableHomeRow"] = True
    save_plugin_config(config)

    print()
    if failures:
        print(f"{len(failures)} check(s) FAILED:")
        for failure in failures:
            print("  -", failure)
        sys.exit(1)
    print("All checks passed.")

    # For the pictures: leave one film partly watched, so the home screen has a Continue Watching row to sit under.
    try:
        films = call("GET", f"/Items?userId={user_id}&Recursive=true&IncludeItemTypes=Movie&SearchTerm=Other%20Day%20Movie").get("Items", [])
        if films:
            call("POST", f"/UserItems/{films[0]['Id']}/UserData?userId={user_id}", body={"PlaybackPositionTicks": 12000000})
        resumable = call("GET", f"/UserItems/Resume?userId={user_id}&mediaTypes=Video").get("Items", [])
        print("Partly watched, for the Continue Watching row:", names_of(resumable))
    except Exception as error:  # the pictures still work without it
        print("Could not leave a film partly watched:", error)
    # Leave what the screenshot step needs.
    with open(sys.argv[2] + ".session", "w", encoding="utf-8") as handle:
        json.dump({"base": BASE, "user": USER, "password": PASSWORD, "token": token, "userId": user_id, "serverId": session.get("ServerId")}, handle)


main()
