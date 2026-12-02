using Jellyfin.Plugin.Versionist.Api;
using Jellyfin.Plugin.Versionist.Editions;
using Jellyfin.Plugin.Versionist.Web;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.Versionist;

/// <summary>
/// Registers the plugin services.
/// </summary>
public class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<EditionService>();

        // Inject the label script into the web app.
        serviceCollection.AddTransient<IStartupFilter, WebInjectionStartupFilter>();

        // Title suffix and version names for the other apps.
        serviceCollection.Configure<MvcOptions>(options => options.Filters.Add<TitleSuffixFilter>());
    }
}
