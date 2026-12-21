using GeoContext;

internal static class ResearchEndpoints
{
    internal static void MapResearch(this WebApplication app, string cookie)
    {
        var group = app.MapGroup("/api/research");
        group.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var db = http.RequestServices.GetRequiredService<Store>();
            var ticket = db.Read(http.Request.Cookies[cookie], DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (ticket == null) return Results.Unauthorized();
            http.Items["user"] = ticket;
            return await next(context);
        });

        static Ticket Owner(HttpContext http) => (Ticket)http.Items["user"]!;
        group.MapGet("/", (HttpContext http, ResearchService service) => service.Workspace(Owner(http)));
        group.MapGet("/{id:guid}/{version:int}", (Guid id, int version, HttpContext http, ResearchService service) =>
            service.Get(Owner(http), new(id, version)) is { } item ? Results.Ok(item) : Results.NotFound());
        group.MapPost("/", (Proposal proposal, HttpContext http, ResearchService service) =>
        {
            try
            {
                var rows = service.Create(Owner(http), proposal);
                var key = rows[^1].Key;
                return Results.Created($"/api/research/{key.Id}/{key.Version}", rows);
            }
            catch (ResearchException e)
            {
                return Results.UnprocessableEntity(new { error = e.Message });
            }
        });
    }
}
