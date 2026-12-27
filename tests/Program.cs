using System.Security.Claims;
using System.Text.Json;
using FilmsCompanion;
using Jellyfin.Data.Enums;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Querying;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;

SQLitePCL.Batteries_V2.Init();
static void Check(bool state,string what){if(!state)throw new Exception("FAIL: "+what);Console.WriteLine("PASS: "+what);}
var root=Path.Combine(Path.GetTempPath(),"films-companion-test-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var a=Guid.NewGuid();var b=Guid.NewGuid();var c=Guid.NewGuid();var outsider=Guid.NewGuid();var movie=Guid.NewGuid();
    File.WriteAllText(Path.Combine(root,"settings.json"),JsonSerializer.Serialize(new CompanionSettings{
        RecommendationsEnabled=true,LocalisationEnabled=true,Profiles=new(){{a,"en"},{b,"es"},{c,"de"}}
    }));
    var store=new CompanionStore(root);
    Check(!store.Allowed(outsider),"outsider denied");
    Check(store.Language(a)=="en"&&store.Language(b)=="es"&&store.Language(c)=="de","independent profile default languages");
    var rec=store.Add(a,b,movie,"test only");
    Check(store.List(a,false).Count==0&&store.List(a,true).Count==1&&store.List(b,false).Count==1&&store.List(c,false).Count==0,"only sender and recipient see recommendation");
    Check(!store.MarkRead(c,rec.Id)&&!store.MarkRead(a,rec.Id),"sender and unrelated user cannot mark recipient message read");
    Check(store.MarkRead(b,rec.Id)&&store.List(b,false).Single().ReadAt is not null,"recipient can mark own message read");
    bool blocked=false;try{store.Add(a,outsider,movie,"test");}catch(ArgumentException){blocked=true;}Check(blocked,"non-allowlisted recipient denied");
    store.SaveLanguage(c,"sv");Check(store.Language(c)=="sv"&&store.Language(b)=="es","language update does not affect other users");
    store.SaveTranslation(movie,"es","Descripción de prueba","999");
    store.SaveTranslation(movie,"de","Testbeschreibung","999");
    Check(store.TranslationFresh(movie,"es","999"),"translation cache recognised");
    var filter=new MetadataFilter(store,NullLogger<MetadataFilter>.Instance);
    var original=new BaseItemDto{Id=movie,Type=BaseItemKind.Movie,Overview="Original description",Name="Original name"};
    async Task<object?> Result(Guid user,object body,string? other=null,bool apiKey=false)
    {
        var http=new DefaultHttpContext();http.Request.Method="GET";
        http.User=new ClaimsPrincipal(new ClaimsIdentity(new[]{new Claim("Jellyfin-UserId",user.ToString()),new Claim("Jellyfin-IsApiKey",apiKey.ToString())},"test"));
        if(other is not null)http.Request.QueryString=new QueryString("?userId="+other);
        var ac=new ActionContext(http,new RouteData(),new ActionDescriptor());
        var obj=new ObjectResult(body);
        var ctx=new ResultExecutingContext(ac,new List<IFilterMetadata>(),obj,new object());
        await filter.OnResultExecutionAsync(ctx,()=>Task.FromResult(new ResultExecutedContext(ac,new List<IFilterMetadata>(),obj,new object())));
        return obj.Value;
    }
    var local=(BaseItemDto)(await Result(b,original))!;
    Check(local.Overview=="Descripción de prueba"&&local.Name==original.Name&&original.Overview=="Original description"&&!ReferenceEquals(local,original),"Spanish response uses a clone; original metadata preserved");
    var en=(BaseItemDto)(await Result(a,original))!;
    Check(en.Overview==original.Overview,"English user retains original");
    var foreign=(BaseItemDto)(await Result(b,original,a.ToString()))!;
    Check(foreign.Overview==original.Overview,"explicit other-profile request not translated");
    var key=(BaseItemDto)(await Result(b,original,null,true))!;
    Check(key.Overview==original.Overview,"API keys bypass localisation");
    var query=new QueryResult<BaseItemDto>{Items=[original],StartIndex=1,TotalRecordCount=5};
    var localQuery=(QueryResult<BaseItemDto>)(await Result(b,query))!;
    Check(localQuery.Items.Single().Overview=="Descripción de prueba"&&query.Items.Single().Overview==original.Overview&&localQuery.TotalRecordCount==5&&localQuery.StartIndex==1,"list localisation keeps pagination and source data");
    Check(((BaseItemDto)(await Result(outsider,original))!).Overview==original.Overview,"unknown profile keeps original");
    Console.WriteLine("ALL SMOKE TESTS PASSED");
}
finally{Directory.Delete(root,true);}