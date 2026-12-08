using MediaBrowser.Controller;
using MediaBrowser.Controller.Events;
using MediaBrowser.Controller.Events.Authentication;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.TierSync;

/// <summary>
/// Registers the login event consumer. Jellyfin's EventManager resolves
/// every registered IEventConsumer&lt;T&gt; from DI when it publishes.
/// </summary>
public class ServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IEventConsumer<AuthenticationResultEventArgs>, TierSyncConsumer>();
    }
}
