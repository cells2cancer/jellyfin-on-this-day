using System;
using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.OnThisDay.Configuration;

/// <summary>
/// How one library is treated.
/// </summary>
public class LibrarySetting
{
    /// <summary>
    /// Gets or sets the library id.
    /// </summary>
    public string LibraryId { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the mode: Auto, Normal, HomeVideos or Skip.
    /// </summary>
    public string Mode { get; set; } = LibraryModes.Auto;
}

/// <summary>
/// The names of the library modes.
/// </summary>
public static class LibraryModes
{
    /// <summary>Decide from the library's type.</summary>
    public const string Auto = "Auto";

    /// <summary>Movies and shows: use the release date Jellyfin has.</summary>
    public const string Normal = "Normal";

    /// <summary>Your own videos: use the date in the file name, the recording date or the file's date.</summary>
    public const string HomeVideos = "HomeVideos";

    /// <summary>Never show anything from this library.</summary>
    public const string Skip = "Skip";
}

/// <summary>
/// The names of the places the home rows can go.
/// </summary>
public static class RowPositions
{
    /// <summary>Straight after Continue Watching, or after My Media when there is no Continue Watching row.</summary>
    public const string AfterContinueWatching = "AfterContinueWatching";

    /// <summary>Straight after My Media.</summary>
    public const string AfterMyMedia = "AfterMyMedia";

    /// <summary>Above everything else on the home screen.</summary>
    public const string Top = "Top";

    /// <summary>
    /// Gives back one of the known names, whatever was saved.
    /// </summary>
    /// <param name="value">The saved value.</param>
    /// <returns>A known name.</returns>
    public static string Normalize(string? value)
    {
        if (string.Equals(value, AfterMyMedia, StringComparison.OrdinalIgnoreCase))
        {
            return AfterMyMedia;
        }

        return string.Equals(value, Top, StringComparison.OrdinalIgnoreCase) ? Top : AfterContinueWatching;
    }
}

/// <summary>
/// Plugin settings.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>
    /// Gets or sets the name shown above the home row and used for the collection.
    /// </summary>
    public string Title { get; set; } = "On This Day";

    /// <summary>
    /// Gets or sets a value indicating whether movies are included.
    /// </summary>
    public bool IncludeMovies { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether shows are included on the day they first aired.
    /// </summary>
    public bool IncludeShows { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether episodes are included on the day they aired.
    /// </summary>
    public bool IncludeEpisodes { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether home videos and other videos are included.
    /// </summary>
    public bool IncludeHomeVideos { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether a home video with no other date falls back to its file's date.
    /// </summary>
    public bool UseFileDateForHomeVideos { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the home row is shown in the web client.
    /// </summary>
    public bool EnableHomeRow { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the home screen gets one row each for TV shows, movies and home videos
    /// instead of a single row with everything.
    /// </summary>
    public bool SeparateRows { get; set; } = true;

    /// <summary>
    /// Gets or sets where the home rows go: AfterContinueWatching, AfterMyMedia or Top.
    /// </summary>
    public string RowPosition { get; set; } = RowPositions.AfterContinueWatching;

    /// <summary>
    /// Gets or sets a value indicating whether an "On This Day" collection is kept for TV apps.
    /// </summary>
    public bool EnableCollection { get; set; } = true;

    /// <summary>
    /// Gets or sets a value indicating whether the most recent year comes first.
    /// </summary>
    public bool NewestFirst { get; set; } = true;

    /// <summary>
    /// Gets or sets the most titles the home row shows.
    /// </summary>
    public int MaxRowItems { get; set; } = 50;

    /// <summary>
    /// Gets or sets the per-library settings. Libraries not listed are decided from their type.
    /// </summary>
    public LibrarySetting[] Libraries { get; set; } = Array.Empty<LibrarySetting>();

    /// <summary>
    /// Gets or sets the id of the collection the plugin created. Managed by the plugin.
    /// </summary>
    public string CollectionId { get; set; } = string.Empty;
}
