using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;

namespace Jellyfin.Plugin.OnThisDay;

/// <summary>
/// Shows up in Dashboard, Scheduled Tasks, so the list can be refreshed by hand.
/// The background watcher keeps it current the rest of the time, including after the server wakes from sleep.
/// </summary>
public class RefreshTask : IScheduledTask
{
    private readonly OnThisDayService _service;

    /// <summary>
    /// Initializes a new instance of the <see cref="RefreshTask"/> class.
    /// </summary>
    /// <param name="service">The service.</param>
    public RefreshTask(OnThisDayService service)
    {
        _service = service;
    }

    /// <inheritdoc />
    public string Name => "Refresh On This Day";

    /// <inheritdoc />
    public string Key => "OnThisDayRefresh";

    /// <inheritdoc />
    public string Description => "Finds what came out on today's date in past years and updates the On This Day collection.";

    /// <inheritdoc />
    public string Category => "On This Day";

    /// <inheritdoc />
    public async Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        await _service.SyncAsync(cancellationToken).ConfigureAwait(false);
        progress.Report(100);
    }

    /// <inheritdoc />
    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        return
        [
            new TaskTriggerInfo { Type = TaskTriggerInfoType.DailyTrigger, TimeOfDayTicks = TimeSpan.FromMinutes(1).Ticks }
        ];
    }
}
