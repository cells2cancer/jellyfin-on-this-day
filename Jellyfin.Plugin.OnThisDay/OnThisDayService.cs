using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Plugin.OnThisDay.Configuration;
using MediaBrowser.Controller.Collections;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Entities;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OnThisDay;

/// <summary>
/// One title that came out on today's date in an earlier year.
/// </summary>
/// <param name="Id">The item id.</param>
/// <param name="Name">The item name.</param>
/// <param name="Year">The year it came out.</param>
/// <param name="YearsAgo">How many years ago that was.</param>
/// <param name="Kind">Movie, Series, Episode, Video or HomeVideo.</param>
/// <param name="SortName">The name used to order titles from the same year.</param>
public sealed record OnThisDayItem(Guid Id, string Name, int Year, int YearsAgo, string Kind, string SortName);

/// <summary>
/// A library and how the plugin treats it.
/// </summary>
/// <param name="Id">The library id.</param>
/// <param name="Name">The library name.</param>
/// <param name="Type">The library type.</param>
/// <param name="Mode">The mode in use.</param>
/// <param name="DefaultMode">The mode used when nothing is chosen.</param>
public sealed record LibraryInfo(Guid Id, string Name, string Type, string Mode, string DefaultMode);

/// <summary>
/// Today's titles.
/// </summary>
/// <param name="Date">The day the list is for.</param>
/// <param name="Items">The titles, in display order.</param>
/// <param name="BuiltUtc">When the list was made.</param>
/// <param name="Signature">The settings the list was made with.</param>
public sealed record DaySnapshot(DateOnly Date, IReadOnlyList<OnThisDayItem> Items, DateTime BuiltUtc, string Signature);

/// <summary>
/// Finds what came out on this day and keeps the "On This Day" collection in step.
/// It only reads Jellyfin's own database; it never opens or changes media files.
/// </summary>
public sealed class OnThisDayService
{
    /// <summary>
    /// The marker saved on the collection this plugin creates, so it never touches anyone else's.
    /// </summary>
    public const string MarkerProvider = "OnThisDayPlugin";

    private const string MarkerValue = "1";

    // A day on which this many undated videos share one file date is a day they were copied, not recorded.
    private const int BulkFileDateLimit = 20;

    private static readonly TimeSpan _snapshotLifetime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan _guessLifetime = TimeSpan.FromMinutes(30);

    private readonly ILibraryManager _libraryManager;
    private readonly ICollectionManager _collectionManager;
    private readonly IServerConfigurationManager _serverConfiguration;
    private readonly ILogger<OnThisDayService> _logger;
    private readonly SemaphoreSlim _syncLock = new(1, 1);
    private readonly SemaphoreSlim _syncSignal = new(0, 1);
    private readonly object _buildLock = new();
    private readonly ConcurrentDictionary<Guid, (bool OwnVideos, DateTime CheckedUtc)> _libraryGuesses = new();
    private volatile DaySnapshot? _snapshot;
    private volatile bool _syncing;

    /// <summary>
    /// Initializes a new instance of the <see cref="OnThisDayService"/> class.
    /// </summary>
    /// <param name="libraryManager">Library manager.</param>
    /// <param name="collectionManager">Collection manager.</param>
    /// <param name="serverConfiguration">Server configuration.</param>
    /// <param name="logger">Logger.</param>
    public OnThisDayService(
        ILibraryManager libraryManager,
        ICollectionManager collectionManager,
        IServerConfigurationManager serverConfiguration,
        ILogger<OnThisDayService> logger)
    {
        _libraryManager = libraryManager;
        _collectionManager = collectionManager;
        _serverConfiguration = serverConfiguration;
        _logger = logger;
    }

    /// <summary>
    /// Gets a value indicating whether Jellyfin is set to fold movies or shows into their collections.
    /// With that on, an "On This Day" collection would hide today's titles inside it in the library view,
    /// so the plugin doesn't keep one.
    /// </summary>
    public bool IsGroupingIntoCollectionsOn
    {
        get
        {
            var configuration = _serverConfiguration.Configuration;
            return configuration.EnableGroupingMoviesIntoCollections || configuration.EnableGroupingShowsIntoCollections;
        }
    }

    /// <summary>
    /// Gets today's date on the server.
    /// </summary>
    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    /// <summary>
    /// Asks the background watcher to bring the collection up to date soon.
    /// </summary>
    public void RequestSync()
    {
        try
        {
            if (_syncSignal.CurrentCount == 0)
            {
                _syncSignal.Release();
            }
        }
        catch (SemaphoreFullException)
        {
            // Already asked.
        }
    }

    /// <summary>
    /// Waits until a sync is asked for, or the time is up.
    /// </summary>
    /// <param name="timeout">The longest to wait.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>True if a sync was asked for.</returns>
    public Task<bool> WaitForSyncRequestAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        return _syncSignal.WaitAsync(timeout, cancellationToken);
    }

    /// <summary>
    /// Gets the id of the collection the plugin keeps, if there is one.
    /// </summary>
    /// <returns>The collection id, or null.</returns>
    public Guid? GetCollectionId()
    {
        var configuration = Plugin.Instance?.Configuration;
        if (configuration is null || !configuration.EnableCollection)
        {
            return null;
        }

        return Guid.TryParse(configuration.CollectionId, out var id) && id != Guid.Empty && _libraryManager.GetItemById(id) is BoxSet
            ? id
            : null;
    }

    /// <summary>
    /// Lists the video libraries and how each one is treated.
    /// </summary>
    /// <param name="configuration">The plugin settings.</param>
    /// <returns>The libraries.</returns>
    public IReadOnlyList<LibraryInfo> GetLibraries(PluginConfiguration configuration)
    {
        var result = new List<LibraryInfo>();
        foreach (var folder in _libraryManager.GetUserRootFolder().Children.OfType<CollectionFolder>())
        {
            var defaultMode = DefaultModeFor(folder.CollectionType);
            if (defaultMode is null)
            {
                continue;
            }

            if (defaultMode == LibraryModes.Normal && CanHoldOwnVideos(folder.CollectionType) && LooksLikeOwnVideos(folder))
            {
                defaultMode = LibraryModes.HomeVideos;
            }

            string? chosen = null;
            foreach (var setting in configuration.Libraries ?? Array.Empty<LibrarySetting>())
            {
                if (Guid.TryParse(setting.LibraryId, out var id) && id == folder.Id)
                {
                    chosen = setting.Mode;
                    break;
                }
            }

            var mode = chosen is LibraryModes.Normal or LibraryModes.HomeVideos or LibraryModes.Skip ? chosen! : defaultMode;
            result.Add(new LibraryInfo(folder.Id, folder.Name ?? string.Empty, folder.CollectionType?.ToString() ?? "mixed", mode, defaultMode));
        }

        return result;
    }

    /// <summary>
    /// Gets today's titles. The list is remembered for a few minutes.
    /// </summary>
    /// <param name="rebuild">Make the list again even if a recent one exists.</param>
    /// <returns>Today's titles.</returns>
    public DaySnapshot GetToday(bool rebuild = false)
    {
        var configuration = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var today = Today;
        var signature = SignatureOf(configuration);

        var current = _snapshot;
        if (!rebuild && IsFresh(current, today, signature))
        {
            return current!;
        }

        lock (_buildLock)
        {
            current = _snapshot;
            if (!rebuild && IsFresh(current, today, signature))
            {
                return current!;
            }

            var isNewDay = current is null || current.Date != today;
            var snapshot = Build(today, configuration, signature);
            _snapshot = snapshot;
            if (isNewDay && !_syncing)
            {
                // The collection still holds yesterday's titles.
                RequestSync();
            }

            return snapshot;
        }
    }

    /// <summary>
    /// Makes today's list again and brings the "On This Day" collection in line with it.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>How many titles there are today.</returns>
    public async Task<int> SyncAsync(CancellationToken cancellationToken)
    {
        await _syncLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        _syncing = true;
        try
        {
            var plugin = Plugin.Instance;
            if (plugin is null)
            {
                return 0;
            }

            var configuration = plugin.Configuration;
            _libraryGuesses.Clear();
            var snapshot = GetToday(true);
            var collection = FindCollection(configuration);

            if (!configuration.EnableCollection || IsGroupingIntoCollectionsOn)
            {
                if (collection is not null)
                {
                    RemoveCollection(collection);
                }

                RememberCollection(plugin, null);
                return snapshot.Items.Count;
            }

            var wanted = snapshot.Items.Select(item => item.Id).ToList();
            if (collection is null)
            {
                if (wanted.Count == 0)
                {
                    return 0;
                }

                var title = string.IsNullOrWhiteSpace(configuration.Title) ? "On This Day" : configuration.Title.Trim();
                collection = await _collectionManager.CreateCollectionAsync(new CollectionCreationOptions
                {
                    Name = title,
                    IsLocked = true,
                    ProviderIds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { [MarkerProvider] = MarkerValue },
                    ItemIdList = wanted.Select(id => id.ToString("N", CultureInfo.InvariantCulture)).ToArray()
                }).ConfigureAwait(false);
                RememberCollection(plugin, collection.Id);
                _logger.LogInformation("On This Day: created the collection with {Count} titles for {Date}", wanted.Count, snapshot.Date);
                return wanted.Count;
            }

            RememberCollection(plugin, collection.Id);

            var present = collection.LinkedChildren
                .Where(child => child.ItemId.HasValue)
                .Select(child => child.ItemId!.Value)
                .ToHashSet();
            var wantedSet = wanted.ToHashSet();
            var toRemove = present.Where(id => !wantedSet.Contains(id)).ToList();
            var toAdd = wanted.Where(id => !present.Contains(id)).ToList();

            if (toRemove.Count > 0)
            {
                await _collectionManager.RemoveFromCollectionAsync(collection.Id, toRemove).ConfigureAwait(false);
            }

            if (toAdd.Count > 0)
            {
                await _collectionManager.AddToCollectionAsync(collection.Id, toAdd).ConfigureAwait(false);
            }

            if (toRemove.Count > 0 || toAdd.Count > 0)
            {
                _logger.LogInformation(
                    "On This Day: collection updated for {Date}: {Added} added, {Removed} removed, {Count} titles",
                    snapshot.Date,
                    toAdd.Count,
                    toRemove.Count,
                    wanted.Count);
            }

            return wanted.Count;
        }
        finally
        {
            _syncing = false;
            _syncLock.Release();
        }
    }

    private static bool IsFresh(DaySnapshot? snapshot, DateOnly today, string signature)
    {
        return snapshot is not null
            && snapshot.Date == today
            && string.Equals(snapshot.Signature, signature, StringComparison.Ordinal)
            && DateTime.UtcNow - snapshot.BuiltUtc < _snapshotLifetime;
    }

    private static string SignatureOf(PluginConfiguration configuration)
    {
        var libraries = string.Join(
            ',',
            (configuration.Libraries ?? Array.Empty<LibrarySetting>()).Select(l => l.LibraryId + "=" + l.Mode));
        return string.Join(
            '|',
            configuration.IncludeMovies,
            configuration.IncludeShows,
            configuration.IncludeEpisodes,
            configuration.IncludeHomeVideos,
            configuration.UseFileDateForHomeVideos,
            configuration.NewestFirst,
            libraries);
    }

    private static string? DefaultModeFor(CollectionType? type)
    {
        return type switch
        {
            null => LibraryModes.Normal,
            CollectionType.unknown => LibraryModes.Normal,
            CollectionType.movies => LibraryModes.Normal,
            CollectionType.tvshows => LibraryModes.Normal,
            CollectionType.musicvideos => LibraryModes.Normal,
            CollectionType.folders => LibraryModes.Normal,
            CollectionType.homevideos => LibraryModes.HomeVideos,
            CollectionType.photos => LibraryModes.HomeVideos,
            _ => null
        };
    }

    private static bool CanHoldOwnVideos(CollectionType? type)
    {
        // People often keep their own videos in a library set up as Movies or Shows so they look nicer.
        return type is null or CollectionType.unknown or CollectionType.movies or CollectionType.tvshows or CollectionType.folders;
    }

    private static bool IsExtraOrPart(BaseItem item)
    {
        // Trailers, behind-the-scenes clips and the second half of a two-part file belong to another title.
        return item.ExtraType is not null || item.OwnerId != Guid.Empty;
    }

    private static bool TryGetWindow(int year, DateOnly today, out DateTime from, out DateTime to)
    {
        from = default;
        to = default;
        if (today.Month == 2 && today.Day == 29 && !DateTime.IsLeapYear(year))
        {
            return false;
        }

        var start = new DateTime(year, today.Month, today.Day, 0, 0, 0, DateTimeKind.Utc);
        var end = start.AddDays(1);
        if (today.Month == 2 && today.Day == 28 && !DateTime.IsLeapYear(today.Year) && DateTime.IsLeapYear(year))
        {
            end = end.AddDays(1);
        }

        // Dates are stored in UTC, so reach a little past each end to cover every time zone.
        from = start.AddHours(-15);
        to = end.AddHours(15);
        return true;
    }

    private static OnThisDayItem ToItem(BaseItem item, DateOnly date, DateOnly today, string? kindOverride)
    {
        var name = item.Name ?? string.Empty;
        string kind;
        var sortName = name;
        switch (item)
        {
            case Episode episode:
                kind = "Episode";
                sortName = string.Format(
                    CultureInfo.InvariantCulture,
                    "{0} {1:0000} {2:00000}",
                    episode.SeriesName ?? string.Empty,
                    episode.ParentIndexNumber ?? 0,
                    episode.IndexNumber ?? 0);
                break;
            case Series:
                kind = "Series";
                break;
            case Movie:
                kind = "Movie";
                break;
            default:
                kind = "Video";
                break;
        }

        return new OnThisDayItem(item.Id, name, date.Year, today.Year - date.Year, kindOverride ?? kind, sortName);
    }

    private DaySnapshot Build(DateOnly today, PluginConfiguration configuration, string signature)
    {
        var started = DateTime.UtcNow;
        var zone = TimeZoneInfo.Local;
        var found = new Dictionary<Guid, OnThisDayItem>();

        try
        {
            var libraries = GetLibraries(configuration);
            var modes = libraries.ToDictionary(library => library.Id, library => library.Mode);
            var rootFolders = _libraryManager.GetUserRootFolder().Children.OfType<Folder>().ToList();

            if (libraries.Any(library => library.Mode == LibraryModes.Normal))
            {
                FindReleases(today, configuration, zone, modes, rootFolders, found);
            }

            if (configuration.IncludeHomeVideos)
            {
                foreach (var library in libraries.Where(library => library.Mode == LibraryModes.HomeVideos))
                {
                    FindHomeVideos(library, today, configuration, zone, found);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "On This Day: could not make today's list");
        }

        var ordered = configuration.NewestFirst
            ? found.Values.OrderByDescending(item => item.Year)
            : found.Values.OrderBy(item => item.Year);
        var items = ordered.ThenBy(item => item.SortName, StringComparer.OrdinalIgnoreCase).ToList();

        _logger.LogDebug(
            "On This Day: {Count} titles for {Date}, found in {Elapsed} ms",
            items.Count,
            today,
            (int)(DateTime.UtcNow - started).TotalMilliseconds);

        return new DaySnapshot(today, items, DateTime.UtcNow, signature);
    }

    // Movies, shows and episodes: use the release date Jellyfin has, one small query per year.
    private void FindReleases(
        DateOnly today,
        PluginConfiguration configuration,
        TimeZoneInfo zone,
        Dictionary<Guid, string> modes,
        List<Folder> rootFolders,
        Dictionary<Guid, OnThisDayItem> found)
    {
        var kinds = new List<BaseItemKind>();
        if (configuration.IncludeMovies)
        {
            kinds.Add(BaseItemKind.Movie);
        }

        if (configuration.IncludeShows)
        {
            kinds.Add(BaseItemKind.Series);
        }

        if (configuration.IncludeEpisodes)
        {
            kinds.Add(BaseItemKind.Episode);
        }

        if (configuration.IncludeHomeVideos)
        {
            kinds.Add(BaseItemKind.Video);
            kinds.Add(BaseItemKind.MusicVideo);
        }

        if (kinds.Count == 0)
        {
            return;
        }

        var kindArray = kinds.ToArray();
        var firstYear = FindFirstYear(kindArray);
        for (var year = firstYear; year < today.Year; year++)
        {
            if (!TryGetWindow(year, today, out var from, out var to))
            {
                continue;
            }

            var candidates = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = kindArray,
                Recursive = true,
                IsVirtualItem = false,
                MinPremiereDate = from,
                MaxPremiereDate = to
            });

            foreach (var item in candidates)
            {
                if (found.ContainsKey(item.Id) || IsExtraOrPart(item))
                {
                    continue;
                }

                if (ModeOf(item, rootFolders, modes) != LibraryModes.Normal)
                {
                    continue;
                }

                // A real release date has no time of day. A time stamped into a ripped file by the ripping program does.
                var date = DateRules.FromStoredDate(item.PremiereDate, zone, true);
                if (date is null || !DateRules.IsOnThisDay(date.Value, today))
                {
                    continue;
                }

                found[item.Id] = ToItem(item, date.Value, today, null);
            }
        }
    }

    // Your own videos: the date in the file name, else the recording date, else the folder name, else the file's date.
    private void FindHomeVideos(
        LibraryInfo library,
        DateOnly today,
        PluginConfiguration configuration,
        TimeZoneInfo zone,
        Dictionary<Guid, OnThisDayItem> found)
    {
        var monthFirst = DateRules.ServerPutsMonthFirst;
        var videos = _libraryManager.GetItemList(new InternalItemsQuery
        {
            ParentId = library.Id,
            Recursive = true,
            IsVirtualItem = false,
            IncludeItemTypes = [BaseItemKind.Video, BaseItemKind.MusicVideo, BaseItemKind.Movie, BaseItemKind.Episode]
        });

        var byFileDate = new List<(BaseItem Item, DateOnly Date)>();
        var fileDateCounts = new Dictionary<DateOnly, int>();

        foreach (var item in videos)
        {
            if (found.ContainsKey(item.Id) || IsExtraOrPart(item))
            {
                continue;
            }

            var date = DateRules.FromFileName(item.Path, today, monthFirst)
                ?? DateRules.FromStoredDate(item.PremiereDate, zone, false)
                ?? DateRules.FromFolderName(item.Path, today, monthFirst);

            if (date is not null)
            {
                if (DateRules.IsOnThisDay(date.Value, today))
                {
                    found[item.Id] = ToItem(item, date.Value, today, "HomeVideo");
                }

                continue;
            }

            if (!configuration.UseFileDateForHomeVideos)
            {
                continue;
            }

            var fileDate = DateRules.FromFileTime(item.DateModified, zone);
            if (fileDate is null)
            {
                continue;
            }

            fileDateCounts[fileDate.Value] = fileDateCounts.GetValueOrDefault(fileDate.Value) + 1;
            if (DateRules.IsOnThisDay(fileDate.Value, today))
            {
                byFileDate.Add((item, fileDate.Value));
            }
        }

        foreach (var (item, date) in byFileDate)
        {
            if (fileDateCounts.GetValueOrDefault(date) > BulkFileDateLimit)
            {
                continue;
            }

            found[item.Id] = ToItem(item, date, today, "HomeVideo");
        }
    }

    // A library where almost nothing was identified online holds someone's own videos, not films and series.
    private bool LooksLikeOwnVideos(CollectionFolder folder)
    {
        if (_libraryGuesses.TryGetValue(folder.Id, out var known) && DateTime.UtcNow - known.CheckedUtc < _guessLifetime)
        {
            return known.OwnVideos;
        }

        var ownVideos = false;
        try
        {
            var total = CountVideos(folder.Id, null);
            if (total > 0)
            {
                var identified = Math.Max(
                    CountVideos(folder.Id, query => query.HasTmdbId = true),
                    Math.Max(
                        CountVideos(folder.Id, query => query.HasImdbId = true),
                        CountVideos(folder.Id, query => query.HasTvdbId = true)));
                ownVideos = identified * 10 < total;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "On This Day: could not look at library {Name}", folder.Name);
        }

        _libraryGuesses[folder.Id] = (ownVideos, DateTime.UtcNow);
        return ownVideos;
    }

    private int CountVideos(Guid libraryId, Action<InternalItemsQuery>? narrow)
    {
        var query = new InternalItemsQuery
        {
            ParentId = libraryId,
            Recursive = true,
            IsVirtualItem = false,
            IncludeItemTypes = [BaseItemKind.Movie, BaseItemKind.Episode, BaseItemKind.Video]
        };
        narrow?.Invoke(query);
        return _libraryManager.GetCount(query);
    }

    private int FindFirstYear(BaseItemKind[] kinds)
    {
        try
        {
            var oldest = _libraryManager.GetItemList(new InternalItemsQuery
            {
                IncludeItemTypes = kinds,
                Recursive = true,
                IsVirtualItem = false,
                MinPremiereDate = new DateTime(1850, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                OrderBy = new[] { (ItemSortBy.PremiereDate, SortOrder.Ascending) },
                Limit = 1
            });

            if (oldest.Count > 0 && oldest[0].PremiereDate.HasValue)
            {
                return Math.Max(1850, oldest[0].PremiereDate!.Value.Year - 1);
            }

            // Nothing in the library has a release date.
            return DateTime.Now.Year;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "On This Day: could not find the oldest title, starting from 1900");
            return 1900;
        }
    }

    private string ModeOf(BaseItem item, List<Folder> rootFolders, Dictionary<Guid, string> modes)
    {
        foreach (var folder in _libraryManager.GetCollectionFolders(item, rootFolders))
        {
            if (modes.TryGetValue(folder.Id, out var mode))
            {
                return mode;
            }
        }

        return LibraryModes.Skip;
    }

    private BoxSet? FindCollection(PluginConfiguration configuration)
    {
        if (Guid.TryParse(configuration.CollectionId, out var id)
            && id != Guid.Empty
            && _libraryManager.GetItemById(id) is BoxSet known
            && IsOurs(known))
        {
            return known;
        }

        // The settings file may have been lost; look for the collection by its marker.
        try
        {
            var folder = _collectionManager.GetCollectionsFolder(false).GetAwaiter().GetResult();
            return folder?.Children.OfType<BoxSet>().FirstOrDefault(IsOurs);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "On This Day: could not look through the collections");
            return null;
        }
    }

    private static bool IsOurs(BoxSet collection)
    {
        return string.Equals(collection.GetProviderId(MarkerProvider), MarkerValue, StringComparison.Ordinal);
    }

    private void RemoveCollection(BoxSet collection)
    {
        if (!IsOurs(collection))
        {
            return;
        }

        try
        {
            // Only the collection's own small folder inside Jellyfin's data folder is removed. Media is never touched.
            var collectionsRoot = Path.Combine(_serverConfiguration.ApplicationPaths.DataPath, "collections");
            var ownFolder = !string.IsNullOrEmpty(collection.Path)
                && collection.Path.StartsWith(collectionsRoot, StringComparison.OrdinalIgnoreCase)
                && collection.Path.Length > collectionsRoot.Length + 1;
            _libraryManager.DeleteItem(collection, new DeleteOptions { DeleteFileLocation = ownFolder }, true);
            _logger.LogInformation("On This Day: removed the collection");
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "On This Day: could not remove the collection");
        }
    }

    private void RememberCollection(Plugin plugin, Guid? id)
    {
        var value = id.HasValue ? id.Value.ToString("N", CultureInfo.InvariantCulture) : string.Empty;
        if (string.Equals(plugin.Configuration.CollectionId, value, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        plugin.Configuration.CollectionId = value;
        try
        {
            plugin.SaveConfiguration();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "On This Day: could not save the settings file");
        }
    }
}
