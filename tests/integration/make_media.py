"""Makes a small library of made-up videos whose dates are (or are not) today's month and day.

Prints what the plugin is expected to find, as JSON. Run with TZ set to the server's time zone.
"""
import datetime
import json
import os
import shutil
import sys
import time

root = sys.argv[1]
base = os.path.join(root, "base.mp4")
base_tall = os.path.join(root, "base_tall.mp4")
today = datetime.date.today()

# A different day, never February 29.
other = today + datetime.timedelta(days=100)
if (other.month, other.day) == (2, 29):
    other += datetime.timedelta(days=1)

# Leap years only, so every "today" date is real even on February 29.
def on_day(year):
    return datetime.date(year, today.month, today.day)

def off_day(year):
    return datetime.date(year, other.month, other.day)

def write(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8") as handle:
        handle.write(text)

def video(path, modified=None, source=None):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    shutil.copyfile(source or base, path)
    if modified is not None:
        stamp = time.mktime(datetime.datetime(modified.year, modified.month, modified.day, 12, 0, 0).timetuple())
        os.utime(path, (stamp, stamp))

movies = os.path.join(root, "movies")
shows = os.path.join(root, "shows")
home = os.path.join(root, "home")
tapes = os.path.join(root, "tapes")

# Titles Jellyfin identified online carry ids like these; a library full of them is films and series.
MOVIE_IDS = '<uniqueid type="tmdb" default="true">{0}</uniqueid><uniqueid type="imdb">tt{0:07d}</uniqueid>'
EPISODE_IDS = '<uniqueid type="tvdb" default="true">{0}</uniqueid>'

# Movies
video(os.path.join(movies, "On Day Movie (1996)", "On Day Movie (1996).mp4"))
write(os.path.join(movies, "On Day Movie (1996)", "On Day Movie (1996).nfo"),
      f"<movie><title>On Day Movie</title><year>1996</year><premiered>{on_day(1996).isoformat()}</premiered>{MOVIE_IDS.format(900001)}</movie>")
video(os.path.join(movies, "Other Day Movie (2000)", "Other Day Movie (2000).mp4"))
write(os.path.join(movies, "Other Day Movie (2000)", "Other Day Movie (2000).nfo"),
      f"<movie><title>Other Day Movie</title><year>2000</year><premiered>{off_day(2000).isoformat()}</premiered>{MOVIE_IDS.format(900002)}</movie>")
# A ripped disc Jellyfin knows nothing about: the only date is the one the ripping program stamped into the file.
os.makedirs(os.path.join(movies, "Ripped No Info (2004)"), exist_ok=True)

# Shows
write(os.path.join(shows, "Test Show (1992)", "tvshow.nfo"),
      f"<tvshow><title>Test Show</title><premiered>{off_day(1992).isoformat()}</premiered></tvshow>")
video(os.path.join(shows, "Test Show (1992)", "Season 01", "Test Show S01E01.mp4"))
write(os.path.join(shows, "Test Show (1992)", "Season 01", "Test Show S01E01.nfo"),
      f"<episodedetails><title>The One On This Day</title><season>1</season><episode>1</episode><aired>{on_day(2004).isoformat()}</aired>{EPISODE_IDS.format(800001)}</episodedetails>")
video(os.path.join(shows, "Test Show (1992)", "Season 01", "Test Show S01E02.mp4"))
write(os.path.join(shows, "Test Show (1992)", "Season 01", "Test Show S01E02.nfo"),
      f"<episodedetails><title>The One On Another Day</title><season>1</season><episode>2</episode><aired>{off_day(2004).isoformat()}</aired>{EPISODE_IDS.format(800002)}</episodedetails>")
write(os.path.join(shows, "Premiere Show (1996)", "tvshow.nfo"),
      f"<tvshow><title>Premiere Show</title><premiered>{on_day(1996).isoformat()}</premiered></tvshow>")
video(os.path.join(shows, "Premiere Show (1996)", "Season 01", "Premiere Show S01E01.mp4"))
write(os.path.join(shows, "Premiere Show (1996)", "Season 01", "Premiere Show S01E01.nfo"),
      f"<episodedetails><title>Pilot</title><season>1</season><episode>1</episode><aired>{off_day(2008).isoformat()}</aired>{EPISODE_IDS.format(800003)}</episodedetails>")

# Home videos
video(os.path.join(home, f"{on_day(2016).isoformat()} Birthday party.mp4"))
video(os.path.join(home, "Old tape transfer.mp4"), modified=on_day(2008))
video(os.path.join(home, f"{today.month:02d}-{today.day:02d}-2020 Zoo.mp4"))
video(os.path.join(home, f"{on_day(2000).isoformat()} Wedding", "clip one.mp4"), modified=off_day(2012))
video(os.path.join(home, "Random clip.mp4"), modified=off_day(2012))
# The name says another day; the file's own date says today. The name wins.
video(os.path.join(home, f"VID_{off_day(2012).strftime('%Y%m%d')}_101500.mp4"), modified=on_day(2012))
# "Beach trip.mp4" is added by run.sh with a recording date inside the file.
# A video shot holding the phone upright.
video(os.path.join(home, f"{on_day(1988).isoformat()} Phone clip.mp4"), source=base_tall)

# Someone's own videos kept in a library that was set up as Movies. Nothing in it was identified online.
video(os.path.join(tapes, f"{on_day(1992).isoformat()} Lake house.mp4"))
video(os.path.join(tapes, "Graduation.mp4"), modified=off_day(2012))

print(json.dumps({
    "today": today.isoformat(),
    "recorded_stamp": f"{on_day(2012).isoformat()}T16:00:00Z",
    "ripped_stamp": f"{on_day(2016).isoformat()}T18:23:11Z",
    # Newest first; titles from the same year in name order.
    "expected": [
        {"match": "Zoo", "year": 2020, "kind": "HomeVideo"},
        {"match": "Birthday party", "year": 2016, "kind": "HomeVideo"},
        {"match": "Beach trip", "year": 2012, "kind": "HomeVideo"},
        {"match": "Old tape transfer", "year": 2008, "kind": "HomeVideo"},
        {"match": "The One On This Day", "year": 2004, "kind": "Episode"},
        {"match": "clip one", "year": 2000, "kind": "HomeVideo"},
        {"match": "On Day Movie", "year": 1996, "kind": "Movie"},
        {"match": "Premiere Show", "year": 1996, "kind": "Series"},
        {"match": "Lake house", "year": 1992, "kind": "HomeVideo"},
        {"match": "Phone clip", "year": 1988, "kind": "HomeVideo"},
    ],
    "not_expected": ["Other Day Movie", "Ripped No Info", "Test Show", "The One On Another Day", "Pilot", "Random clip", "VID_", "Graduation"],
    "video_files": 16,
}, indent=2))
