using System.Reflection;
using Jellyfin.Api.Extensions;
using Jellyfin.Data.Enums;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging;

namespace FilmsCompanion;

public sealed class MetadataFilter(CompanionStore store, ILogger<MetadataFilter> logger) : IAsyncResultFilter
{
    private static readonly MethodInfo CloneMethod=typeof(object).GetMethod("MemberwiseClone",BindingFlags.Instance|BindingFlags.NonPublic)!;
    public async Task OnResultExecutionAsync(ResultExecutingContext context,ResultExecutionDelegate next)
    {
        try
        {
            var http=context.HttpContext;
            if(store.Settings.LocalisationEnabled && HttpMethodsIsGet(http.Request.Method) && http.User.Identity?.IsAuthenticated==true && !http.User.GetIsApiKey())
            {
                var current=http.User.GetUserId();
                // Bearbeta aldrig svar som uttryckligen avser en annan profil.
                var requested=http.Request.Query["userId"].ToString();
                if(string.IsNullOrEmpty(requested)&&http.Request.RouteValues.TryGetValue("userId",out var route))requested=route?.ToString()??"";
                if(store.Allowed(current)&&(string.IsNullOrEmpty(requested)||(Guid.TryParse(requested,out var id)&&id==current)))
                {
                    if(context.Result is ObjectResult obj && IsMovieResult(obj.Value))
                    {
                        http.Response.Headers.CacheControl="private, no-store";
                        var language=store.Language(current);
                        if(language!="en")obj.Value=Localise(obj.Value!,language);
                    }
                    else if(context.Result is JsonResult json && IsMovieResult(json.Value))
                    {
                        http.Response.Headers.CacheControl="private, no-store";
                        var language=store.Language(current);
                        if(language!="en")json.Value=Localise(json.Value!,language);
                    }
                }
            }
        }
        catch(Exception ex){logger.LogWarning(ex,"Films Companion localisation fallback");}
        await next();
    }
    private static bool HttpMethodsIsGet(string method)=>string.Equals(method,"GET",StringComparison.OrdinalIgnoreCase);
    private static bool IsMovieResult(object? v)=>v is BaseItemDto { Type:BaseItemKind.Movie } or QueryResult<BaseItemDto> or IEnumerable<BaseItemDto>;
    private object Localise(object source,string language)
    {
        IEnumerable<BaseItemDto> list=source switch
        {
            BaseItemDto one=>[one],
            QueryResult<BaseItemDto> query=>query.Items,
            IEnumerable<BaseItemDto> many=>many,
            _=>[]
        };
        // DTO:erna kan återanvändas av Jellyfin. Klona innan beskrivningen ändras.
        var items=list.ToArray();
        var translations=store.GetTranslations(items.Where(x=>x.Type==BaseItemKind.Movie&&!string.IsNullOrWhiteSpace(x.Overview)).Select(x=>x.Id),language);
        if(translations.Count==0)return source;
        BaseItemDto Convert(BaseItemDto dto)
        {
            if(dto.Type!=BaseItemKind.Movie||string.IsNullOrWhiteSpace(dto.Overview)||!translations.TryGetValue(dto.Id,out var translated))return dto;
            var copy=(BaseItemDto)CloneMethod.Invoke(dto,null)!;copy.Overview=translated;return copy;
        }
        if(source is BaseItemDto oneItem)return Convert(oneItem);
        if(source is QueryResult<BaseItemDto> q)return new QueryResult<BaseItemDto>{Items=items.Select(Convert).ToArray(),TotalRecordCount=q.TotalRecordCount,StartIndex=q.StartIndex};
        return items.Select(Convert).ToArray();
    }
}