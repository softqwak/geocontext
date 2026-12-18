internal sealed record Deployment(bool Public, string Origin)
{
    internal static Deployment Read(IConfiguration config)
    {
        const string local = "https://geocontext.localhost";
        var mode = config["DeploymentMode"] ?? "Local";
        var auth = config["AuthenticationMode"];
        var origin = config["PublicOrigin"];
        if (mode == "Local" && auth is null or "LocalTest" && origin is null or local)
            return new(false, local);

        // Публичный запуск требует явного отключения протокола первой версии.
        if (mode != "Public" || auth != "Disabled" ||
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || uri.IsLoopback || !uri.IsDefaultPort ||
            origin != "https://" + uri.IdnHost || config["AllowedHosts"] != uri.IdnHost + ";localhost" ||
            string.Equals(config["ASPNETCORE_FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Недопустимая конфигурация публикации или входа.");
        return new(true, origin);
    }
}
