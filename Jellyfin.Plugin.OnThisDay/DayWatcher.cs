using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.OnThisDay;

/// <summary>
/// Keeps the collection on today's date. A timer set for midnight is missed when the server is asleep,
/// so this looks at the clock every couple of minutes instead and catches up as soon as the server is awake.
/// </summary>
public class DayWatcher : BackgroundService
{
    private static readonly TimeSpan _startDelay = TimeSpan.FromSeconds(40);
    private static readonly TimeSpan _checkEvery = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan _refreshEvery = TimeSpan.FromHours(3);

    private readonly OnThisDayService _service;
    private readonly ILogger<DayWatcher> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="DayWatcher"/> class.
    /// </summary>
    /// <param name="service">The service.</param>
    /// <param name="logger">Logger.</param>
    public DayWatcher(OnThisDayService service, ILogger<DayWatcher> logger)
    {
        _service = service;
        _logger = logger;
    }

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let the server finish starting.
            await Task.Delay(_startDelay, stoppingToken).ConfigureAwait(false);

            var plugin = Plugin.Instance;
            if (plugin is not null)
            {
                // Saving the settings page takes effect right away.
                plugin.ConfigurationChanged += (_, _) => _service.RequestSync();
            }

            DateOnly? syncedFor = null;
            var syncedAt = DateTime.MinValue;

            while (!stoppingToken.IsCancellationRequested)
            {
                var asked = false;
                if (syncedFor is not null)
                {
                    asked = await _service.WaitForSyncRequestAsync(_checkEvery, stoppingToken).ConfigureAwait(false);
                }

                var today = OnThisDayService.Today;
                if (!asked && syncedFor == today && DateTime.UtcNow - syncedAt < _refreshEvery)
                {
                    continue;
                }

                try
                {
                    await _service.SyncAsync(stoppingToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "On This Day: could not update today's list");
                }

                syncedFor = today;
                syncedAt = DateTime.UtcNow;
            }
        }
        catch (OperationCanceledException)
        {
            // The server is shutting down.
        }
    }
}
