using Jellyfin.Data.Enums;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Providers;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace FilmsCompanion;

public sealed class TranslationWorker(CompanionStore store, ILibraryManager library, IProviderManager providers, ILogger<TranslationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if(!store.Settings.LocalisationEnabled)return;
        // Vänta tills Jellyfin har startat. Metadata hämtas per bibliotek, inte per visning.
        await Task.Delay(TimeSpan.FromSeconds(25),stoppingToken);
        while(!stoppingToken.IsCancellationRequested)
        {
            try{await Refresh(stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex){logger.LogWarning(ex,"Films Companion translation cycle failed");}
            await Task.Delay(TimeSpan.FromHours(6),stoppingToken);
        }
    }
    private async Task Refresh(CancellationToken token)
    {
        var languages=store.Settings.TranslationLanguages.Where(l=>CompanionSettings.IsLanguage(l)&&l!="en").Distinct().ToArray();
        var movies=library.GetItemList(new InternalItemsQuery{Recursive=true,IncludeItemTypes=[BaseItemKind.Movie]}).OfType<Movie>().ToArray();
        var updated=0;var unavailable=0;
        foreach(var movie in movies)
        {
            // Endast verifierade TMDb-id:n, aldrig titelgissningar.
            if(!movie.ProviderIds.TryGetValue("Tmdb",out var tmdb)||string.IsNullOrWhiteSpace(tmdb))continue;
            foreach(var language in languages)
            {
                token.ThrowIfCancellationRequested();
                if(store.TranslationFresh(movie.Id,language,tmdb))continue;
                try
                {
                    var info=new MovieInfo{Name=movie.Name,Year=movie.ProductionYear,MetadataLanguage=language,
                        MetadataCountryCode=language switch{"es"=>"ES","de"=>"DE","sv"=>"SE",_=>"US"},
                        ProviderIds=new Dictionary<string,string>{{"Tmdb",tmdb}}};
                    var results=await providers.GetRemoteSearchResults<Movie,MovieInfo>(new RemoteSearchQuery<MovieInfo>{
                        ItemId=movie.Id,SearchProviderName="TheMovieDb",SearchInfo=info,IncludeDisabledProviders=false},token);
                    var match=results.FirstOrDefault(x=>x.ProviderIds.TryGetValue("Tmdb",out var id)&&id==tmdb);
                    var translated=match?.Overview?.Trim();
                    // Cachea även en miss för att undvika återkommande anrop.
                    if(string.IsNullOrWhiteSpace(translated)||string.Equals(translated,movie.Overview?.Trim(),StringComparison.Ordinal)){store.SaveTranslation(movie.Id,language,"",tmdb);unavailable++;}
                    else{store.SaveTranslation(movie.Id,language,translated,tmdb);updated++;}
                }
                catch(OperationCanceledException) when(token.IsCancellationRequested){throw;}
                catch(Exception ex){logger.LogWarning("Films Companion translation failed: {ErrorType}",ex.GetType().Name);}
                await Task.Delay(350,token);
            }
        }
        logger.LogInformation("Films Companion translations: {Updated} added, {Unavailable} unavailable, {Films} movies",updated,unavailable,movies.Length);
    }
}