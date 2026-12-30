# On This Day (Jellyfin plugin)

Shows what you own that came out on today's date in past years: the episode that aired 20 years ago today, the movie released 30 years ago today, the home video you shot 5 years ago today.

Works on Jellyfin 12.0 and newer.

## What you get

- **Rows on the home screen**, one each for TV shows, movies and home videos, with "30 years ago · 1996" under each title. A kind with nothing today gets no row, and you can have one row with everything instead. They show in a web browser, the Jellyfin desktop app, the Jellyfin phone apps, and LG and Samsung TVs. With KefinTweaks they sit at the very top of the home screen.
- **An "On This Day" collection**, refilled every day, for Android TV, Fire TV, Roku and Apple TV. Those apps build their own home screen, so no plugin can add a row there.

## Install

1. In Jellyfin, open **Dashboard → Plugins → Manage Repositories** and add this address:
   ```
   https://raw.githubusercontent.com/cells2cancer/jellyfin-on-this-day/main/manifest.json
   ```
2. Open the plugin catalog, pick **On This Day**, and click **Install**.
3. Restart Jellyfin.

## How it picks the date

| Library | Date used |
|---|---|
| Movies and shows | The release or air date Jellyfin has. A date that a ripping program stamped into a file is not a release date, so a disc Jellyfin couldn't identify is left out. |
| Your own videos | The date in the file name (`2015-12-30 Christmas.mp4`, `VID_20151230_101500.mp4`, `Dec 30 2015.mp4`), then the date recorded inside the video, then the date in the folder name, then the file's own date. |

A library set up in Jellyfin as "Home Videos and Photos" is treated as your own videos. So is a Movies or Shows library where almost nothing was identified online, since that is how many people keep their own videos. Every other video library is treated as movies and shows. You can change this for each library in the settings.

The file's own date is skipped when more than 20 undated videos share it, since that usually means they were all copied that day.

## Settings

**Dashboard → Plugins → On This Day**

- What to include: movies, episodes, shows (on the day they first aired), home videos.
- Where it shows up: the home rows, the collection, or both.
- Separate rows for TV shows, movies and home videos, or one row with everything.
- Name, order (most recent first or oldest first), and how many titles each row shows.
- How each library is treated: movies and shows, my own videos, or left out.
- A box at the top lists what the plugin found for today, with a **Refresh now** button.

## What it does and doesn't touch

- It reads the dates in Jellyfin's own database. It never opens, changes, moves or deletes media files.
- Nothing is sent anywhere. It makes no network calls.
- The home row is added to the page as it is sent to the browser. No Jellyfin file on disk is changed, so it gets along with other plugins and survives Jellyfin updates.
- The only thing it creates is the "On This Day" collection, and that is the only thing it ever removes (when you untick it).
- If Jellyfin is set to group movies or shows into collections, the plugin doesn't keep a collection, because it would hide today's titles inside it in your library. The home row still works.

## The day changes even if the server was asleep

The plugin checks the clock every two minutes instead of relying on a midnight timer, so a server that sleeps overnight shows the right day as soon as it wakes. Opening the home screen also refreshes it.

## Remove it

1. **Dashboard → Plugins → On This Day**: untick **An "On This Day" collection**, then **Save**.
2. Uninstall the plugin and restart Jellyfin.

## Building

Every push is built, checked with unit tests, and then tried on real Jellyfin 12.0 and 12.4 servers with made-up sample videos, including once next to KefinTweaks, JavaScript Injector and File Transformation (see `tests/integration`). To release a new version, change the number in `VERSION` and the text in `RELEASE_NOTES.md`; the next push publishes it and adds it to `manifest.json`.
