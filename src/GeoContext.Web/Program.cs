using GeoContext;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Store>(o=>o.UseSqlite("Data Source=/data/geo.db"));
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo("/keys"));
builder.Services.AddRazorPages();
builder.WebHost.ConfigureKestrel(k=>k.Limits.MaxRequestBodySize=16384);
var app = builder.Build();
var did = Store.ServiceDid("/keys/service.pk8");
using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Store>().Database.EnsureCreated();

const string session = "__Host-geo";
const string attempt = "__Host-attempt";
static long Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
static CookieOptions Cookie(int seconds) => new() {
    HttpOnly=true, Secure=true, SameSite=SameSiteMode.Lax, Path="/", MaxAge=TimeSpan.FromSeconds(seconds)
};
app.Use(async (ctx,next)=>{
    ctx.Response.Headers.CacheControl="no-store";
    ctx.Response.Headers["Referrer-Policy"]="no-referrer";
    ctx.Response.Headers["X-Content-Type-Options"]="nosniff";
    ctx.Response.Headers.ContentSecurityPolicy="default-src 'self'; frame-ancestors 'none'; base-uri 'none'; object-src 'none'";
    if (HttpMethods.IsPost(ctx.Request.Method) &&
        ctx.Request.Headers.Origin.ToString()!="https://geocontext.localhost")
    {
        ctx.Response.StatusCode=403;
        return;
    }
    await next();
});
app.UseStaticFiles();
app.UseRouting();
app.Use(async (ctx,next)=>{
    if (ctx.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.RazorPages.PageActionDescriptor>() is { } page)
    {
        var user=ctx.RequestServices.GetRequiredService<Store>().Read(ctx.Request.Cookies[session],Now());
        if (page.ViewEnginePath=="/Workspace" && user==null) { ctx.Response.Redirect("/auth/login"); return; }
        if (page.ViewEnginePath=="/Login" && user!=null) { ctx.Response.Redirect("/workspace"); return; }
        ctx.Items["user"]=user;
        ctx.Items["did"]=did;
    }
    await next();
});
app.MapGet("/",()=>Results.Redirect("/auth/login"));
app.MapGet("/health",(Store db)=>db.Database.CanConnect()?Results.Ok():Results.StatusCode(503));
app.MapPost("/auth/start", (Start input,HttpContext ctx,Store db)=>{
    if (!Uri.TryCreate(input.Agent,UriKind.Absolute,out var uri) || uri.Scheme!="https" ||
        uri.UserInfo!="" || uri.PathAndQuery!="/" || uri.Fragment!="" || uri.IsUnc)
        return Results.BadRequest();
    var state=Store.Token();
    var browser=Store.Token();
    db.Begin(state,browser,Now());
    ctx.Response.Cookies.Append(attempt,browser,Cookie(300));
    var callback="https://geocontext.localhost/auth/callback?state="+state;
    var url=Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(
        uri.GetLeftPart(UriPartial.Authority)+"/api/viewer/open",new Dictionary<string,string?>{
            ["aud"]=did,["url"]=callback,["path"]=Viewer.Path,["ttlSeconds"]="60"});
    return Results.Ok(new {url});
});
app.MapPost(Viewer.Path,(Exchange input,HttpContext ctx,Store db)=>{
    var now=Now();
    if (input.State?.Length!=64 || ctx.Request.Cookies[attempt] is not string browser ||
        input.Assertion is null || Viewer.Verify(input.Assertion,did,now) is not Verified proof)
        return Results.Unauthorized();
    var token=db.Exchange(input.State,browser,proof,now);
    if (token==null) return Results.Unauthorized();
    ctx.Response.Cookies.Delete(attempt,Cookie(0));
    ctx.Response.Cookies.Append(session,token,Cookie(1800));
    return Results.NoContent();
});
app.MapGet("/api/auth/me",(HttpContext ctx,Store db)=>
    db.Read(ctx.Request.Cookies[session],Now()) is Ticket t ?
        Results.Ok(new {t.Subject,t.Expires,serviceDid=did}) : Results.Unauthorized());
app.MapPost("/api/auth/logout",(HttpContext ctx,Store db)=>{
    if (ctx.Request.Cookies[session] is string token)
        db.Tickets.Where(t=>t.Id==Store.Digest(token)).ExecuteDelete();
    ctx.Response.Cookies.Delete(session,Cookie(0));
    ctx.Response.Cookies.Delete(attempt,Cookie(0));
    return Results.NoContent();
});
app.MapRazorPages();
app.Run();

record Start(string Agent);
record Exchange(string State,Assertion Assertion);
