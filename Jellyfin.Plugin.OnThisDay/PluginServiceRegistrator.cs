using Jellyfin.Plugin.OnThisDay.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.OnThisDay;

/// <summary>
/// Registers the plugin's services.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<OnThisDayService>();
        serviceCollection.AddHostedService<DayWatcher>();

        // Adds the home row script to the page as it is sent to the browser. No file on disk is changed.
        serviceCollection.AddTransient<IStartupFilter, HomeRowStartupFilter>();
    }
}
