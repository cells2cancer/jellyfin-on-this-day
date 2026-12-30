# On This Day

A Jellyfin plugin that shows what you own that came out on today's date in past years: the episode that aired 20 years ago today, the movie released 30 years ago today, the home video you shot 5 years ago today.

It works on **Jellyfin 12.0 and newer**.

![The home screen with one row each for TV shows, movies and home videos](docs/images/home-rows.png)

*The pictures on this page come from the automated test server. The color bars and test patterns are made-up sample videos.*

## Contents

- [What you get](#what-you-get)
- [What you need](#what-you-need)
- [Install](#install)
- [Update](#update)
- [Where the rows show up](#where-the-rows-show-up)
- [The home screen rows](#the-home-screen-rows)
- [The collection](#the-collection)
- [How it picks the date](#how-it-picks-the-date)
- [How it treats each library](#how-it-treats-each-library)
- [Settings](#settings)
- [When the list refreshes](#when-the-list-refreshes)
- [What it does and doesn't touch](#what-it-does-and-doesnt-touch)
- [Other plugins](#other-plugins)
- [Troubleshooting](#troubleshooting)
- [Known limits](#known-limits)
- [Remove it](#remove-it)
- [Version history](#version-history)
- [For developers](#for-developers)

## What you get

**Rows on the home screen.** One row each for TV shows, movies and home videos. Under every title is how long ago it came out and the year, such as "30 years ago · 1996". A kind with nothing today gets no row. You can have a single row with everything instead.

**An "On This Day" collection.** It holds the same titles and is refilled every day. It is there for TV apps that can't show the rows, and it is what opens when you click a row's title.

**A settings page** that lists exactly what the plugin found for today, so you can check it without guessing.

## What you need

- Jellyfin **12.0 or newer**. The plugin does not install on Jellyfin 10.x; Jellyfin hides plugins built for a newer version than the server.
- Nothing else. It needs no other plugin, no account and no internet access.

## Install

1. In Jellyfin, open **Dashboard → Plugins → Manage Repositories** and click **+**.
2. Give it the name `On This Day` and this address, then save:
   ```
   https://raw.githubusercontent.com/cells2cancer/jellyfin-on-this-day/main/manifest.json
   ```
3. Go back to **Plugins**. Find **On This Day** in the list, or type it in the search box, and click **Install**.
4. Restart Jellyfin (**Dashboard → Restart**).
5. Load the Jellyfin home page fresh: close the Jellyfin app and open it again, or press **Ctrl+F5** in a browser. Jellyfin reconnects after a restart but keeps the old page, and the rows only arrive with a freshly loaded page.

The rows appear when at least one thing you own matches today's date. To see what the plugin found, open **Dashboard → Plugins → On This Day**.

## Update

1. Open **Dashboard → Plugins → On This Day**.
2. Click **Install** to get the newest version.
3. Restart Jellyfin. The old version keeps running until you do.
4. Load the home page fresh, as in step 5 above.

If the newest version isn't offered, Jellyfin is holding on to an old copy of the plugin list. Remove the repository under **Manage Repositories**, add it again, and go back to **Plugins**.

## Where the rows show up

The rows are drawn by a small script that runs in Jellyfin's web page. Any app that shows that page gets the rows. Apps that build their own home screen can't, so they get the collection.

| App | Home screen rows | Collection |
|---|---|---|
| Web browser | Yes | Yes |
| Jellyfin desktop app | Yes | Yes |
| Jellyfin for Android and iOS (phones and tablets) | Yes | Yes |
| LG TV app (webOS) | Yes | Yes |
| Samsung TV app (Tizen) | Not confirmed | Yes |
| Android TV, Fire TV, Roku, Apple TV, Kodi and other native apps | No | Yes |

The automated tests check the rows in a desktop browser and in a browser set up as a phone. The other apps marked "Yes" load the same page from the server; they are the apps other web-page plugins such as KefinTweaks list as supported. The Samsung app may use its own built-in copy of Jellyfin's page, which the server can't add rows to.

## The home screen rows

- **On This Day · TV Shows** has episodes that aired on this day, and shows that first aired on this day.
- **On This Day · Movies** has movies released on this day.
- **On This Day · Home Videos** has your own videos from this day, plus music videos and other loose videos.

Each card has three lines:

| Kind | Line 1 | Line 2 | Line 3 |
|---|---|---|---|
| Episode | The show's name | `S3:E11 - Episode name` | `30 years ago · 1996` |
| Show | The show's name | `First aired` | `30 years ago · 1996` |
| Movie | The movie's name | `Movie` | `30 years ago · 1996` |
| Home video | The video's name | `Home video` | `5 years ago · 2021` |

Other details:

- **Order.** Most recent year first (1 year ago, then 2, then 3). Titles from the same year are in name order, and episodes of one show are in episode order. You can switch to oldest first.
- **Pictures.** Cards are wide. Episodes and home videos use their own still. Movies and shows use their wide artwork. When a title only has a tall poster, or a video was shot holding the phone upright, the picture is fitted inside the frame instead of being cropped.
- **Watched.** A title you've already watched has Jellyfin's usual tick in the corner.
- **Clicking.** A card opens that title. The row's title opens the collection.
- **How many.** Up to 50 titles in each row. You can change that.
- **Who sees what.** Each person only sees titles from libraries they have access to. The plugin sends the page a list of ids and years, and the page then asks Jellyfin for those titles as the signed-in person.
- **Where.** Straight after Continue Watching, so the home screen reads My Media, Continue Watching, On This Day. When there is no Continue Watching row, the rows go after My Media. You can choose after My Media or the very top instead. This is the same on Jellyfin's standard home screen and with KefinTweaks.
- **Moving along a row.** On a computer, a row with more titles than fit has left and right arrows at its top right, like Jellyfin's own rows. Each click moves by as many whole cards as fit. On a phone or tablet you swipe. The rows never show a scrollbar.

With one row instead of three, the row is called "On This Day · December 30" and holds everything together.

![The rows on a KefinTweaks home screen](docs/images/home-rows-kefintweaks.png)

*The same rows on a home screen run by KefinTweaks.*

## The collection

![The On This Day collection](docs/images/collection.png)

- It is called **On This Day** and lives under **Collections**. Jellyfin lays it out by kind, the same as any collection.
- It holds everything for today, with no limit.
- It is refilled when the day changes. See [When the list refreshes](#when-the-list-refreshes).
- It is only made once there is something to put in it. On a day with nothing, an existing collection is emptied, not removed.
- The plugin marks the collection it made and only ever changes or removes that one. A collection of your own that happens to be called "On This Day" is left alone.
- The name is taken from the **Name** setting when the collection is first made. Changing the setting later changes the row titles but does not rename a collection that already exists. To rename it, untick the collection in the settings, save, tick it again and save.

**If Jellyfin is set to group movies or shows into collections**, the plugin does not keep a collection. With that setting on, Jellyfin hides every title that belongs to a collection inside the collection in your library view, so today's titles would vanish from your Movies and Shows pages for the day. The settings page tells you when this is the reason. The home screen rows still work.

## How it picks the date

"Today" is the date on the server, in the server's time zone.

A title matches when its month and day are today's and its year is earlier than this year. Titles from this year are never shown. On February 28 of a year with no leap day, titles from February 29 are shown too.

### Movies, shows and episodes

The plugin uses the release date or air date that Jellyfin has for the title. That date comes from wherever Jellyfin got the title's details: an online source such as TMDb or TVDB, or an NFO file next to the video.

Two things are left out on purpose:

- **A date stamped into the file by a ripping program.** When Jellyfin can't identify a disc you ripped, the only date it has is the moment the file was made. That is not a release date, and showing your copy of a 1994 film on the anniversary of the day you ripped it would be wrong. The plugin tells the two apart by the time of day: a real release date has none, and a stamp does. Once you identify the title in Jellyfin, it gets a real release date and shows up.
- **Missing episodes.** Episodes Jellyfin lists but you don't have are skipped. So are trailers and other extras.

### Your own videos

For a library of your own videos, the plugin takes the first of these that gives a full date:

1. **A date in the file name.**
2. **The date recorded inside the video.** Phones and most cameras save this. It is the date Jellyfin shows for the video.
3. **A date in the name of the folder the video is in.**
4. **The file's own date** (when it was last changed), as Jellyfin recorded it during its scan.

The file name comes first because a date someone typed is deliberate. A video that was converted or edited often has the conversion date recorded inside it.

Dates the plugin can read in a file or folder name:

| Written as | Examples |
|---|---|
| Year, month, day | `2015-12-30 Christmas.mp4`, `2015.12.30.mp4`, `Trip 2015_12_30.mkv` |
| Year, month, day run together | `20151230.mp4`, `VID_20151230_101500.mp4`, `PXL_20211230_184501123.mp4` |
| Month name first | `Dec 30 2015 sledding.mp4`, `December 30th, 2015.mp4` |
| Day first, month name | `30 Dec 2015.mp4`, `4th of July 1999.mp4` |
| Month, day, year in numbers | `12-30-2015 Zoo.mp4` |
| Day, month, year in numbers | `30-12-2015 Zoo.mp4` |

Things to know:

- A name with only a year, such as `Christmas 2015.mp4`, has no day, so it gives no date.
- A date like `03-04-2015` could be March 4 or April 3. The plugin reads it the way the server's own region writes dates. On a server set up for the United States, that is March 4.
- Dates that can't exist (February 30) and dates in the future are ignored.
- A recording time is read in the server's time zone. A video shot at 9 pm on December 30 belongs to December 30, even though it was already December 31 in UTC.

**The file's own date** is the least reliable, so it comes last and has a guard. Copying or restoring a batch of files often stamps them all with the day of the copy. When more than 20 undated videos in a library share one file date, the plugin treats that date as a copy date and ignores it for all of them. You can turn the file date off altogether in the settings.

## How it treats each library

Each video library is treated one of three ways:

| Treatment | Meaning |
|---|---|
| **Movies and shows** | Use the release or air date, as described above. |
| **My own videos** | Use the file name, recorded date, folder name, then file date. |
| **Left out** | Nothing from this library is ever shown. |

The plugin decides by itself, and you can override it for any library in the settings:

| Library | Treated as |
|---|---|
| Set up as "Home Videos and Photos" | My own videos |
| Set up as Movies, Shows or mixed content, and Jellyfin identified its titles online | Movies and shows |
| Set up as Movies, Shows or mixed content, but fewer than 1 in 10 of its videos were identified online | My own videos |
| Music Videos | Movies and shows |
| Music, Books, Collections, Playlists, Live TV | Ignored. These hold nothing the plugin shows. |

The third line is there because many people keep their own videos in a library set up as Movies or Shows so that Jellyfin lays them out more nicely. "Identified online" means the title has a TMDb, IMDb or TVDB id.

In a library of your own videos, everything is treated as a home video, whatever Jellyfin calls it, and goes in the Home Videos row.

## Settings

**Dashboard → Plugins → On This Day**

![The settings page](docs/images/settings.png)

The box at the top says what today's date is on the server and lists every title found for today, with its kind, year and how long ago. **Refresh now** makes the list again, looks at every library again and updates the collection.

| Setting | Starts as | What it does |
|---|---|---|
| Movies | On | Include movies. |
| Episodes, on the day each one aired | On | Include episodes. |
| Shows, on the day they first aired | On | Include a show itself on the anniversary of its first episode. |
| Home videos and other videos | On | Include your own videos, music videos and loose videos. |
| A row on the home screen | On | Show the rows. With this off, Jellyfin's page is sent exactly as it is. Reload the page after changing it. |
| Rows on the home screen | One row each for TV shows, movies and home videos | Or one row with everything. |
| Where the rows go on the home screen | After Continue Watching | Or after My Media, or at the very top. With no Continue Watching row to follow, the rows go after My Media. Reload the page after changing it. |
| An "On This Day" collection | On | Keep the collection. Unticking it removes the collection. |
| Name | On This Day | The start of each row title, and the collection's name when it is first made. |
| Order | Most recent first | Or oldest first. |
| Most titles in each home row | 50 | From 1 to 200. With one combined row, this is the limit for that row. |
| Your libraries | Decided by the plugin | For each library: Movies and shows, My own videos, or Leave this library out. |
| If one of my own videos has no date at all, use the file's date | On | The last-resort date for home videos, with the batch guard described above. |

Settings take effect when you save. The collection follows within a couple of seconds. For the rows, reload the home page.

## When the list refreshes

The list is made again:

- when the date changes on the server
- every three hours, to pick up anything you added
- when you save the settings or press **Refresh now**
- when Jellyfin's scheduled task **Refresh On This Day** runs (**Dashboard → Scheduled Tasks**, once a day just after midnight, and whenever you run it by hand)
- when someone opens the home screen and the list is more than ten minutes old

**A server that sleeps is handled.** A timer set for midnight is missed if the server is asleep at midnight. So the plugin looks at the clock every two minutes instead, and the first thing it does after the server wakes on a new day is make the new list. Opening the home screen on a new day does the same.

The web page keeps the rows it loaded for five minutes. Something you just added to your library can therefore take up to about fifteen minutes to appear in a row. Pressing **Refresh now** and reloading the page shows it right away.

## What it does and doesn't touch

- **It reads Jellyfin's database and nothing else.** It never opens, changes, moves, renames or deletes a media file. Even the "file's own date" is the one Jellyfin already recorded, not a fresh look at the disk.
- **It sends nothing anywhere.** The plugin makes no network calls. It needs no internet access.
- **It changes no Jellyfin file.** The rows are added to Jellyfin's page as the page is sent to the browser. The copy on disk stays as Jellyfin shipped it. A Jellyfin update can't undo the rows, and removing the plugin leaves nothing behind.
- **It leaves the rest of the home screen alone.** The script adds its own rows. It does not hide, move or change any other row.
- **The only thing it creates** is the "On This Day" collection, and that is the only thing it ever removes. Its settings are in the usual plugin settings file.
- **If anything goes wrong** while adding the rows to the page, the page is sent unchanged. The rows are missing, and everything else works.

## Other plugins

The plugin is tested next to **KefinTweaks**, **JavaScript Injector** and **File Transformation**, which many people use to change the home screen. Every push is run on a Jellyfin 12.0 server with all three installed (JavaScript Injector 4.2.0.0 and File Transformation 3.0.3.0 at the time of writing), and the run checks that the rows appear, sit in the right place and have working arrows. That run depends on other people's download servers, so a failure there is reported but does not hold up a release.

- KefinTweaks draws its own home screen, hides Jellyfin's standard rows and puts its rows in order by number. The On This Day rows take the number of the row they follow and sit directly below it: KefinTweaks' Continue Watching, or its My Media when there is no Continue Watching.
- KefinTweaks draws its own arrows on its rows. The On This Day rows have their own too, in the same place and with the same look.
- JavaScript Injector and File Transformation also add things to Jellyfin's page as it is sent. In the test, the page ends up carrying this plugin's script and JavaScript Injector's side by side.

Plugins that replace the home screen in other ways have not been tested. If the rows are missing, the collection still works, and the settings page still shows today's list.

## Troubleshooting

**On This Day isn't in the plugin list after adding the repository.**
- Check your Jellyfin version: it is in the top-left corner of the Dashboard, under the server's name. It must be 12.0 or newer.
- Remove the repository under **Manage Repositories** and add it again. Jellyfin can hold on to an old copy of the list.

**The rows are in the wrong place.**
- Open **Dashboard → Plugins → On This Day** and check **Where the rows go on the home screen**.
- Load the page fresh: close the app and reopen it, or press Ctrl+F5 in a browser.
- With no Continue Watching row on your home screen, the rows go after My Media. With neither, they go to the top.

**A row has a scrollbar under it and no arrows.**
- That was version 1.1.0 and older, in a browser that reports no mouse (a touch screen, a remote-desktop session). Update to 1.2.0 or newer, restart Jellyfin and load the page fresh.

**It's installed, but there are no rows.**
1. Restart Jellyfin. A plugin does nothing until the restart after it was installed.
2. Load the page fresh: close the app and reopen it, or press Ctrl+F5 in a browser.
3. Open **Dashboard → Plugins → On This Day**. If the box at the top says nothing you own came out on this day, there is nothing to show today. Rows only appear on days with a match.
4. On that page, check that **A row on the home screen** is ticked.

**I updated, but the rows look the same as before.**
The old version runs until Jellyfin is restarted, and the page keeps the old rows until it is loaded fresh. Restart, then reload. A single row titled "On This Day · December 30" is how version 1.0 looked; version 1.1 and later show separate rows unless you chose one row in the settings.

**One of my home videos doesn't show on its day.**
- Check which date it has. In order: a date in the file name, the date recorded inside the video, a date in the folder name, the file's own date.
- Check how its library is treated on the settings page. A library of your own videos should say **My own videos**.
- The surest fix is to put the date in the file name, such as `2015-12-30 Christmas.mp4`.

**A video shows on the wrong day.**
- A home video from a library treated as your own videos may be using the file's date, which changes when a file is copied by some tools. Put the date in the file name, or untick the file-date setting.
- If it is one day off, check the time zone of the server.

**A movie I ripped shows up as a home video, or on an odd date.**
Its library is being treated as your own videos, probably because Jellyfin identified few of its titles. Set that library to **Movies and shows** on the settings page.

**A movie or episode I own never shows.**
Jellyfin has no release date for it. Open the title in Jellyfin: if it shows no release date, use **Identify** so Jellyfin can look it up.

**There is no collection.**
- Check that **An "On This Day" collection** is ticked.
- If the settings page shows a note about grouping, Jellyfin is set to group movies or shows into collections, and the plugin deliberately keeps no collection. See [The collection](#the-collection).
- The collection is first made on a day that has at least one match.

**Looking at the log.**
Everything the plugin writes to Jellyfin's log starts with `On This Day:`. Search the log for that.

## Known limits

- The rows only show in apps that use Jellyfin's web page. Native TV apps get the collection.
- Row titles and labels are in English.
- Photos are not included.
- The rows can go after Continue Watching, after My Media or at the very top. Other places can't be chosen.
- A title Jellyfin has no date for can't be matched. For movies and episodes that means identifying it; for your own videos it means a date in the name.
- Matching is by whole day in the server's time zone.

## Remove it

1. Open **Dashboard → Plugins → On This Day**, untick **An "On This Day" collection**, and click **Save**. This removes the collection.
2. On the plugin's page, click **Uninstall**.
3. Restart Jellyfin.

Nothing else was changed, so nothing else needs undoing.

## Version history

| Version | What changed |
|---|---|
| 1.2.0 | The rows come after Continue Watching (My Media, Continue Watching, On This Day), also with KefinTweaks, where they used to float to the top. A new setting chooses the place. The rows have their own left and right arrows and never show a scrollbar. |
| 1.1.0 | TV shows, movies and home videos each get their own row. The limit on titles applies to each row. One combined row can still be chosen. |
| 1.0.1 | Works on Jellyfin 12.0 and newer. Version 1.0.0 only installed on 12.4. |
| 1.0.0 | First release: the home row, the collection, the settings page. |

## For developers

### Layout

| Path | What it is |
|---|---|
| `Jellyfin.Plugin.OnThisDay/Plugin.cs` | The plugin's entry point and id. |
| `Jellyfin.Plugin.OnThisDay/Configuration/PluginConfiguration.cs` | The settings and their defaults. |
| `Jellyfin.Plugin.OnThisDay/Configuration/configPage.html` | The settings page. |
| `Jellyfin.Plugin.OnThisDay/DateRules.cs` | All the date logic: reading dates from names, telling release dates from stamps, matching today. It has no Jellyfin types in it. |
| `Jellyfin.Plugin.OnThisDay/OnThisDayService.cs` | Finds today's titles, decides how each library is treated, keeps the collection in step. |
| `Jellyfin.Plugin.OnThisDay/DayWatcher.cs` | The background check that notices a new day, including after sleep. |
| `Jellyfin.Plugin.OnThisDay/RefreshTask.cs` | The scheduled task shown in the Dashboard. |
| `Jellyfin.Plugin.OnThisDay/Api/OnThisDayController.cs` | The endpoints below. |
| `Jellyfin.Plugin.OnThisDay/Web/HomeRowStartupFilter.cs` | Adds one script tag to the web page as it is served. |
| `Jellyfin.Plugin.OnThisDay/Web/onThisDay.js` | The script that draws the rows. |
| `Jellyfin.Plugin.OnThisDay.Tests/` | Unit tests for the date logic. |
| `tests/integration/` | Runs the plugin on real Jellyfin servers. |
| `scripts/update_manifest.py` | Adds a release to `manifest.json`. |
| `manifest.json` | The catalog Jellyfin installs from. |
| `VERSION`, `RELEASE_NOTES.md` | The version to release and its notes. |

### How it finds today's titles

- **Movies and shows.** One small query for each past year, asking for titles whose release date falls on today's month and day, with some slack on each side for time zones. Each hit is then checked exactly. This avoids loading the whole library.
- **Own videos.** Every video in those libraries is looked at, because the date may be in the name and not in the database.
- The result is kept for ten minutes.

### How the rows reach the page

A piece of ASP.NET Core middleware sits in front of Jellyfin's web server. For a `GET` of `/web/index.html` or `/web/`, it asks the rest of the server for the whole page, uncompressed, adds one line before `</body>`:

```html
<script data-plugin="OnThisDay" defer src="../OnThisDay/ClientScript"></script>
```

and sends the result. The response loses its `ETag` and `Last-Modified` headers so that a browser can't keep the changed page under the file's old tag. Every other request passes straight through. A page that isn't a normal HTML page (not status 200, not `text/html`, or larger than 4 MB) is sent unchanged.

### Where the rows go, and how they scroll

The script adds one holder to the home screen and draws the rows inside it.

- **Jellyfin's standard home screen.** Rows are laid out in the order they sit in the page, so the holder is put straight after the Continue Watching row. That row is recognised by its shape: a plain heading over a row that follows video playback. It is in the page even when it is empty and hidden, so the place holds on a day with nothing to continue.
- **KefinTweaks.** Its rows are marked with `data-section-id` and laid out by the CSS `order` number, not by where they sit in the page. The holder takes the same number as the row it follows (`continueWatching` or `continueWatchingAndNextUp`, else `my-media`) and sits straight after it in the page, which puts it directly below.
- Rows on the home screen load one at a time, so the place is checked again whenever the page changes.

On a TV the rows use Jellyfin's own scroller, which follows the remote. Everywhere else each row is a plain sideways-scrolling strip with its scrollbar hidden, plus two arrow buttons on a computer. Jellyfin's scroller is not used there because it replaces its arrows with a scrollbar whenever the browser reports no mouse: a touch screen, a remote-desktop session, a computer with no mouse plugged in. Jellyfin also loads the styles for its arrows only once one of its own rows shows some, so the script carries those styles itself.

### Endpoints

| Endpoint | Who can call it | What it does |
|---|---|---|
| `GET /OnThisDay/Today` | Any signed-in user | Today's titles for the rows. |
| `GET /OnThisDay/ClientScript` | Anyone | The row script. |
| `GET /OnThisDay/Status` | Administrators | What the settings page shows. |
| `POST /OnThisDay/Refresh` | Administrators | Makes the list again, updates the collection, returns the status. |

`GET /OnThisDay/Today` returns:

```json
{
  "Enabled": true,
  "Title": "On This Day",
  "Date": "2026-12-30",
  "DateLabel": "December 30",
  "SeparateRows": true,
  "Position": "AfterContinueWatching",
  "CollectionId": "0123456789abcdef0123456789abcdef",
  "Total": 3,
  "Items": [
    { "Id": "…", "Year": 2004, "YearsAgo": 22, "Label": "22 years ago", "Kind": "Episode", "Row": "tv" },
    { "Id": "…", "Year": 1996, "YearsAgo": 30, "Label": "30 years ago", "Kind": "Movie", "Row": "movies" },
    { "Id": "…", "Year": 2020, "YearsAgo": 6, "Label": "6 years ago", "Kind": "HomeVideo", "Row": "home" }
  ]
}
```

`Kind` is `Movie`, `Series`, `Episode`, `Video` or `HomeVideo`. `Row` is `tv`, `movies` or `home`. `Position` is `AfterContinueWatching`, `AfterMyMedia` or `Top`. `Total` counts every title today, including any past the row limit. It carries no names: the page fetches the items from Jellyfin itself, as the signed-in user.

`GET /OnThisDay/Status` returns the date, the count, every title's name, year, label and kind, whether the collection exists, whether Jellyfin's grouping setting is on, and each library with its id, name, type, the treatment in use and the treatment the plugin would choose.

### Building

You need the .NET 10 SDK.

```
dotnet build Jellyfin.Plugin.OnThisDay --configuration Release
```

The plugin is built against Jellyfin 12.0.0, the oldest Jellyfin 12, so that every 12.x server can install it. It uses nothing that differs between 12.0 and 12.4.

To try a build by hand, copy `Jellyfin.Plugin.OnThisDay.dll` into a folder named `OnThisDay_1.0.0.0` inside the server's `plugins` folder and restart Jellyfin.

### Tests

**Unit tests** cover the date logic: every way a date can be written in a name, names that must not be read as dates, release dates against stamps, time zones and leap days.

```
dotnet test Jellyfin.Plugin.OnThisDay.Tests
```

**Server tests** start a real Jellyfin server in Docker, build a small library of made-up videos whose dates are or are not today's, and check about 60 things, among them:

- the right titles are found, in the right order, with the right years, and the wrong ones are left out
- a ripped file with only a stamped date is left out
- a Movies library where nothing was identified is treated as own videos
- the collection is made, kept, removed when turned off, made again, and not kept while Jellyfin groups movies into collections
- no video is lost from the library along the way
- every setting does what it says
- the page carries the row script exactly once, other files are untouched, and with the rows turned off the page is byte-for-byte Jellyfin's own

```
bash tests/integration/run.sh Jellyfin.Plugin.OnThisDay/bin/Release/net10.0/Jellyfin.Plugin.OnThisDay.dll
```

| Variable | Meaning |
|---|---|
| `JELLYFIN_VERSION` | Which server to test on, such as `12.0`. Default `12.4`. |
| `KEEP_SERVER=1` | Leave the test server running afterwards on port 8096. |
| `WITH_OTHER_PLUGINS=1` | Also install JavaScript Injector and File Transformation from their own catalogs. |

**Browser tests** (`tests/integration/screenshot.mjs`) sign in to the test server in a real browser and check that:

- the rows come straight after Continue Watching
- a row with more titles than fit has both arrows at its top right, the arrows move it to the end and back and switch off at each end, and a row that fits has none
- no row shows a scrollbar
- all of that still holds in a browser that reports no mouse, where Jellyfin's own rows lose their arrows
- on a phone the rows have no arrows and can be swiped
- a row's title opens the collection, and the settings page opens and saves

They also take the pictures used on this page.

Every push runs the unit tests and the server tests on Jellyfin 12.4 and 12.0; a release needs all of them to pass. The browser tests, and one more run on 12.0 next to KefinTweaks, JavaScript Injector and File Transformation, also run on every push and report their result without holding up a release. See `.github/workflows/ci.yml`.

### Releasing

1. Change the number in `VERSION`.
2. Write what changed in `RELEASE_NOTES.md`. Jellyfin shows this text in its plugin catalog.
3. Add a line to the version history above.
4. Push to `main`.

When the push has passed the unit tests and the server tests, and that version has not been released before, the workflow publishes a GitHub release with the plugin zip and adds it to `manifest.json`. A push that doesn't change `VERSION` is tested and nothing is published.
