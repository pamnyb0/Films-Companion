using Jellyfin.Api.Extensions;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace FilmsCompanion;

[ApiController]
[Authorize]
[Route("FilmsCompanion")]
public sealed class CompanionController(CompanionStore store, IUserManager users, ILibraryManager library) : ControllerBase
{
    // Identiteten kommer uteslutande från Jellyfins autentiserade session.
    private Guid Actor => User.GetIsApiKey() ? Guid.Empty : User.GetUserId();
    private bool IsAllowed => store.Allowed(Actor) && users.GetUserById(Actor) is not null;
    private bool Eligible(Guid id) => store.Allowed(id) && users.GetUserById(id) is not null;
    private bool CanRecommend => store.Settings.RecommendationsEnabled && Eligible(Actor);
    private IActionResult PrivateResponse(object data)
    {
        Response.Headers.CacheControl="private, no-store";
        return Ok(data);
    }
    [HttpGet("Me")]
    public IActionResult Me() => !IsAllowed ? Forbid() : PrivateResponse(new
    {
        Language=store.Language(Actor),
        RecommendationsEnabled=CanRecommend,
        store.Settings.LocalisationEnabled
    });
    [HttpPut("Language")]
    public IActionResult SetLanguage([FromBody] LanguageRequest request)
    {
        if(!IsAllowed || !store.Settings.LocalisationEnabled)return Forbid();
        if(!CompanionSettings.IsLanguage(request.Language))return BadRequest();
        store.SaveLanguage(Actor,request.Language);
        return PrivateResponse(new { request.Language });
    }
    [HttpGet("Recipients")]
    public IActionResult Recipients([FromQuery] Guid itemId)
    {
        if(!IsAllowed || !CanRecommend)return Forbid();
        if(itemId==Guid.Empty || library.GetItemById<Movie>(itemId,Actor) is null)return NotFound();
        return PrivateResponse(store.Settings.Profiles.Keys.Where(id=>id!=Actor)
            .Select(id=>users.GetUserById(id))
            .Where(user=>user is not null && Eligible(user.Id) && library.GetItemById<Movie>(itemId,user.Id) is not null)
            .Select(user=>new { Id=user!.Id, Name=user.Username }).ToArray());
    }
    [HttpPost("Recommendations")]
    public IActionResult Send([FromBody] SendRequest body)
    {
        if(!IsAllowed || !CanRecommend)return Forbid();
        if(!Eligible(body.RecipientId)||body.RecipientId==Actor)return BadRequest();
        if(body.ItemId==Guid.Empty||library.GetItemById<Movie>(body.ItemId,Actor) is null||library.GetItemById<Movie>(body.ItemId,body.RecipientId) is null)return NotFound();
        var message=(body.Message??"").Trim();
        if(message.Length>2000)return BadRequest("Message is too long");
        try { var r=store.Add(Actor,body.RecipientId,body.ItemId,message);return PrivateResponse(new { r.Id,r.CreatedAt }); }
        catch(InvalidOperationException){return StatusCode(429);}
    }
    [HttpGet("Inbox")]
    public IActionResult Inbox([FromQuery] bool sent=false)
    {
        if(!IsAllowed || !CanRecommend)return Forbid();
        var mine=store.List(Actor,sent);
        var items=mine.Where(r=>store.Allowed(r.SenderId)&&store.Allowed(r.RecipientId))
            .Select(r=>new { Rec=r, Movie=library.GetItemById<Movie>(r.ItemId,Actor) })
            .Where(x=>x.Movie is not null)
            .Select(x=>new { x.Rec.Id,x.Rec.ItemId,x.Rec.Message,x.Rec.CreatedAt,x.Rec.ReadAt,
                Film=x.Movie!.Name, Sender=users.GetUserById(x.Rec.SenderId)?.Username??"",
                Recipient=users.GetUserById(x.Rec.RecipientId)?.Username??"" }).ToArray();
        return PrivateResponse(new { Items=items,Unread=sent?0:items.Count(x=>x.ReadAt is null) });
    }
    [HttpPost("Recommendations/{id:guid}/Read")]
    public IActionResult Read(Guid id)
    {
        if(!IsAllowed||!CanRecommend)return Forbid();
        return store.MarkRead(Actor,id)?NoContent():NotFound();
    }
    // Skriptet innehåller inga konton, hemligheter eller meddelanden.
    [AllowAnonymous]
    [HttpGet("web.js")]
    public IActionResult Script()
    {
        var stream=typeof(CompanionController).Assembly.GetManifestResourceStream("FilmsCompanion.web.companion.js");
        if(stream is null)return NotFound();
        Response.Headers.CacheControl="no-cache";
        return File(stream,"application/javascript");
    }
}
public sealed record LanguageRequest(string Language);
public sealed record SendRequest(Guid RecipientId,Guid ItemId,string? Message);