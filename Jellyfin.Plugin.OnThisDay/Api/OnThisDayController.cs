using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Jellyfin.Plugin.OnThisDay.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.OnThisDay.Api;

/// <summary>
/// Endpoints used by the home row and the settings page.
/// </summary>
[ApiController]
[Route("OnThisDay")]
public class OnThisDayController : ControllerBase
{
    private const string ScriptResource = "Jellyfin.Plugin.OnThisDay.Web.onThisDay.js";

    private readonly OnThisDayService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="OnThisDayController"/> class.
    /// </summary>
    /// <param name="service">The service.</param>
    public OnThisDayController(OnThisDayService service)
    {
        _service = service;
    }

    /// <summary>
    /// Gets today's titles. Only ids and years are returned; the client then asks Jellyfin for the items itself,
    /// so each user only ever sees what they are allowed to see.
    /// </summary>
    /// <returns>Today's titles.</returns>
    [HttpGet("Today")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<TodayDto> GetToday()
    {
        var configuration = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var today = OnThisDayService.Today;
        var result = new TodayDto
        {
            Enabled = configuration.EnableHomeRow,
            Title = string.IsNullOrWhiteSpace(configuration.Title) ? "On This Day" : configuration.Title.Trim(),
            Date = today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateLabel = today.ToString("MMMM d", CultureInfo.InvariantCulture)
        };

        if (!configuration.EnableHomeRow)
        {
            return result;
        }

        var snapshot = _service.GetToday();
        var limit = Math.Clamp(configuration.MaxRowItems, 1, 200);
        result.SeparateRows = configuration.SeparateRows;
        result.Position = RowPositions.Normalize(configuration.RowPosition);
        result.Date = snapshot.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        result.DateLabel = snapshot.Date.ToString("MMMM d", CultureInfo.InvariantCulture);
        result.Total = snapshot.Items.Count;
        result.CollectionId = _service.GetCollectionId()?.ToString("N", CultureInfo.InvariantCulture);

        // The limit is for each row, so a long list of episodes can't crowd the movies out.
        IEnumerable<OnThisDayItem> shown = configuration.SeparateRows
            ? snapshot.Items.GroupBy(item => RowOf(item.Kind)).SelectMany(row => row.Take(limit))
            : snapshot.Items.Take(limit);
        result.Items = shown
            .Select(item => new TodayItemDto
            {
                Id = item.Id.ToString("N", CultureInfo.InvariantCulture),
                Year = item.Year,
                YearsAgo = item.YearsAgo,
                Label = DateRules.YearsAgoLabel(item.YearsAgo),
                Kind = item.Kind,
                Row = RowOf(item.Kind)
            })
            .ToArray();
        return result;
    }

    private static string RowOf(string kind)
    {
        return kind switch
        {
            "Episode" or "Series" => "tv",
            "Movie" => "movies",
            _ => "home"
        };
    }

    /// <summary>
    /// Gets the script that draws the home row in the web client.
    /// </summary>
    /// <returns>The script.</returns>
    [HttpGet("ClientScript")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public ActionResult GetClientScript()
    {
        var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ScriptResource);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "no-cache";
        return File(stream, "application/javascript");
    }

    /// <summary>
    /// Gets what the settings page shows: today's count, the collection, and the libraries.
    /// </summary>
    /// <returns>The status.</returns>
    [HttpGet("Status")]
    [Authorize(Policy = "RequiresElevation")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<StatusDto> GetStatus()
    {
        return BuildStatus(false);
    }

    /// <summary>
    /// Makes today's list again and updates the collection now.
    /// </summary>
    /// <returns>The status afterwards.</returns>
    [HttpPost("Refresh")]
    [Authorize(Policy = "RequiresElevation")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<StatusDto>> Refresh()
    {
        await _service.SyncAsync(HttpContext.RequestAborted).ConfigureAwait(false);
        return BuildStatus(false);
    }

    private StatusDto BuildStatus(bool rebuild)
    {
        var configuration = Plugin.Instance?.Configuration ?? new PluginConfiguration();
        var snapshot = _service.GetToday(rebuild);
        return new StatusDto
        {
            Date = snapshot.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DateLabel = snapshot.Date.ToString("MMMM d", CultureInfo.InvariantCulture),
            Count = snapshot.Items.Count,
            HasCollection = _service.GetCollectionId().HasValue,
            GroupingIntoCollectionsOn = _service.IsGroupingIntoCollectionsOn,
            Titles = snapshot.Items
                .Take(200)
                .Select(item => new StatusTitleDto
                {
                    Name = item.Name,
                    Year = item.Year,
                    Label = DateRules.YearsAgoLabel(item.YearsAgo),
                    Kind = item.Kind
                })
                .ToArray(),
            Libraries = _service.GetLibraries(configuration)
                .Select(library => new LibraryDto
                {
                    Id = library.Id.ToString("N", CultureInfo.InvariantCulture),
                    Name = library.Name,
                    Type = library.Type,
                    Mode = library.Mode,
                    DefaultMode = library.DefaultMode
                })
                .ToArray()
        };
    }
}

/// <summary>
/// Today's titles for the home row.
/// </summary>
public class TodayDto
{
    /// <summary>Gets or sets a value indicating whether the home row is on.</summary>
    public bool Enabled { get; set; }

    /// <summary>Gets or sets the row title.</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>Gets or sets today's date on the server, as yyyy-MM-dd.</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>Gets or sets today's date written out, such as "December 30".</summary>
    public string DateLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether TV shows, movies and home videos each get their own row.</summary>
    public bool SeparateRows { get; set; }

    /// <summary>Gets or sets where the rows go on the home screen: AfterContinueWatching, AfterMyMedia or Top.</summary>
    public string Position { get; set; } = RowPositions.AfterContinueWatching;

    /// <summary>Gets or sets the id of the On This Day collection, if there is one.</summary>
    public string? CollectionId { get; set; }

    /// <summary>Gets or sets how many titles there are today, including any past the row's limit.</summary>
    public int Total { get; set; }

    /// <summary>Gets or sets the titles.</summary>
    public TodayItemDto[] Items { get; set; } = Array.Empty<TodayItemDto>();
}

/// <summary>
/// One title in the home row.
/// </summary>
public class TodayItemDto
{
    /// <summary>Gets or sets the item id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the year it came out.</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets how many years ago that was.</summary>
    public int YearsAgo { get; set; }

    /// <summary>Gets or sets the label, such as "30 years ago".</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind: Movie, Series, Episode, Video or HomeVideo.</summary>
    public string Kind { get; set; } = string.Empty;

    /// <summary>Gets or sets the row it belongs in when rows are separate: tv, movies or home.</summary>
    public string Row { get; set; } = string.Empty;
}

/// <summary>
/// What the settings page shows.
/// </summary>
public class StatusDto
{
    /// <summary>Gets or sets today's date on the server, as yyyy-MM-dd.</summary>
    public string Date { get; set; } = string.Empty;

    /// <summary>Gets or sets today's date written out.</summary>
    public string DateLabel { get; set; } = string.Empty;

    /// <summary>Gets or sets how many titles there are today.</summary>
    public int Count { get; set; }

    /// <summary>Gets or sets a value indicating whether the collection exists.</summary>
    public bool HasCollection { get; set; }

    /// <summary>Gets or sets a value indicating whether Jellyfin folds titles into collections in library views.</summary>
    public bool GroupingIntoCollectionsOn { get; set; }

    /// <summary>Gets or sets today's titles.</summary>
    public StatusTitleDto[] Titles { get; set; } = Array.Empty<StatusTitleDto>();

    /// <summary>Gets or sets the video libraries.</summary>
    public LibraryDto[] Libraries { get; set; } = Array.Empty<LibraryDto>();
}

/// <summary>
/// One title on the settings page.
/// </summary>
public class StatusTitleDto
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the year.</summary>
    public int Year { get; set; }

    /// <summary>Gets or sets the label, such as "30 years ago".</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the kind.</summary>
    public string Kind { get; set; } = string.Empty;
}

/// <summary>
/// One library on the settings page.
/// </summary>
public class LibraryDto
{
    /// <summary>Gets or sets the library id.</summary>
    public string Id { get; set; } = string.Empty;

    /// <summary>Gets or sets the library name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the library type.</summary>
    public string Type { get; set; } = string.Empty;

    /// <summary>Gets or sets the mode in use.</summary>
    public string Mode { get; set; } = string.Empty;

    /// <summary>Gets or sets the mode used when nothing is chosen.</summary>
    public string DefaultMode { get; set; } = string.Empty;
}
