using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace FilmsCompanion;

public sealed class CompanionConfiguration : BasePluginConfiguration { }

public sealed class Plugin(IApplicationPaths paths, IXmlSerializer serializer)
    : BasePlugin<CompanionConfiguration>(paths, serializer)
{
    public override string Name => "Films Companion";
    public override Guid Id => Guid.Parse("1747df03-61d1-438b-be16-01cfb0318b77");
    public override string Description => "Private film recommendations and multilingual descriptions.";
}

public sealed class ServiceRegistrator : IPluginServiceRegistrator
{
    public void RegisterServices(IServiceCollection services, IServerApplicationHost applicationHost)
    {
        services.AddSingleton<CompanionStore>();
        services.AddScoped<MetadataFilter>();
        services.Configure<MvcOptions>(options => options.Filters.AddService<MetadataFilter>());
        services.AddHostedService<TranslationWorker>();
    }
}