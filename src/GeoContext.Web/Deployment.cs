using System.Net;

namespace GeoContext;

internal sealed record LocalAgent(string Name, string Url);

internal sealed record Deployment(bool Public, string Origin, IReadOnlyList<LocalAgent> Agents)
{
    private const string local = "https://geocontext.localhost";

    internal static Deployment Read(IConfiguration config)
    {
        var mode = config["DeploymentMode"] ?? "Local";
        var auth = config["AuthenticationMode"];
        var origin = config["PublicOrigin"];
        if (mode == "Local" && auth is null or "LocalTest" && origin is null or local)
        {
            var effective = config["LocalOrigin"] ?? local;
            if (!IsLocalOrigin(effective) && !IsPrivateNetworkOrigin(effective, config))
                throw new InvalidOperationException("Недопустимый локальный адрес.");
            return new(false, effective, ReadAgents(config));
        }

        // Полный функционал за внешним шлюзом с обязательной проверкой на периметре
        // (Basic Auth или клиентский сертификат). Включается только явно: DeploymentMode=Edge,
        // EdgeAuth=true и канонический публичный HTTPS-origin (IP или DNS-имя).
        if (mode == "Edge")
        {
            if (!(auth is null or "LocalTest") ||
                !bool.TryParse(config["EdgeAuth"], out var edgeAuth) || !edgeAuth ||
                !IsEdgeOrigin(origin) || !AllowedHostsContain(config, origin!))
                throw new InvalidOperationException("Недопустимая конфигурация защищённого шлюзом узла.");
            return new(false, origin!, ReadAgents(config));
        }

        // Публичный запуск требует явного отключения протокола первой версии.
        if (mode != "Public" || auth != "Disabled" ||
            !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || uri.IsLoopback || !uri.IsDefaultPort ||
            origin != "https://" + uri.IdnHost || config["AllowedHosts"] != uri.IdnHost + ";localhost" ||
            string.Equals(config["ASPNETCORE_FORWARDEDHEADERS_ENABLED"], "true", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Недопустимая конфигурация публикации или входа.");
        return new(true, origin, []);
    }

    private static bool IsLocalOrigin(string value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo != "" ||
            uri.PathAndQuery != "/" || uri.Fragment != "" || uri.IsUnc ||
            !(uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
              uri.Host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) ||
              IPAddress.TryParse(uri.Host, out var ip) && IPAddress.IsLoopback(ip)))
            return false;
        return string.Equals(value, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
    }

    // Частная наложенная сеть (например, Tailscale): адрес доступен только устройствам владельца.
    // Включается явно, чтобы локальный вход версии 1 нельзя было случайно открыть в интернет.
    private static bool IsPrivateNetworkOrigin(string value, IConfiguration config)
    {
        if (!bool.TryParse(config["PrivateNetwork"], out var enabled) || !enabled)
            return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo != "" ||
            uri.PathAndQuery != "/" || uri.Fragment != "" || uri.IsUnc ||
            IPAddress.TryParse(uri.Host, out _))
            return false;
        return string.Equals(value, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase);
    }

    // Публичный адрес полного узла за шлюзом с проверкой на периметре: только HTTPS,
    // стандартный порт 443, публичный IPv4 или DNS-имя (не localhost/локальные зоны).
    private static bool IsEdgeOrigin(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo != "" ||
            uri.PathAndQuery != "/" || uri.Fragment != "" || uri.IsUnc || !uri.IsDefaultPort ||
            !string.Equals(value, uri.GetLeftPart(UriPartial.Authority), StringComparison.OrdinalIgnoreCase))
            return false;
        if (IPAddress.TryParse(uri.Host, out var ip))
        {
            if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork) return false;
            var b = ip.GetAddressBytes();
            return !(b[0] == 10 || b[0] == 127 || b[0] == 0 || b[0] >= 224 ||
                     b[0] == 172 && b[1] is >= 16 and <= 31 ||
                     b[0] == 192 && b[1] == 168 ||
                     b[0] == 169 && b[1] == 254 ||
                     b[0] == 100 && b[1] is >= 64 and <= 127);
        }
        var host = uri.IdnHost.TrimEnd('.');
        return host.Contains('.') && !host.Equals("localhost", StringComparison.OrdinalIgnoreCase) &&
               !host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase) &&
               !host.EndsWith(".local", StringComparison.OrdinalIgnoreCase);
    }

    private static bool AllowedHostsContain(IConfiguration config, string origin)
    {
        var host = new Uri(origin).IdnHost;
        return (config["AllowedHosts"] ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(x => x == "*" || x.Equals(host, StringComparison.OrdinalIgnoreCase));
    }

    private static IReadOnlyList<LocalAgent> ReadAgents(IConfiguration config)
    {
        var configured = config.GetSection("LocalAgents").GetChildren().ToArray();
        if (configured.Length == 0)
            return [new("Север", "https://agent1.localhost"), new("Вега", "https://agent2.localhost")];
        var agents = new List<LocalAgent>(configured.Length);
        foreach (var item in configured)
        {
            var name = item["Name"]?.Trim();
            var url = item["Url"]?.Trim();
            if (string.IsNullOrWhiteSpace(name) || !IsAgentOrigin(url))
                throw new InvalidOperationException("Недопустимый локальный агент.");
            agents.Add(new(name, url!));
        }
        return agents;
    }

    private static bool IsAgentOrigin(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
        uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo == "" &&
        uri.PathAndQuery == "/" && uri.Fragment == "" && !uri.IsUnc;
}
