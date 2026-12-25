using System.Net;

namespace GeoContext;

internal enum AuthenticationKind
{
    LocalTest,
    Disabled,
    ViewerV2
}

internal sealed record AgentHint(string Name, string Url, string Did, bool LegacyV1 = false);

internal sealed record Deployment(
    bool Public,
    AuthenticationKind Authentication,
    string Origin,
    string LandingOrigin,
    IReadOnlyList<AgentHint> Agents,
    int SessionTtlSeconds,
    string OwnerDid = "")
{
    private const string local = "https://geocontext.localhost";

    internal bool ViewerV2 => Authentication == AuthenticationKind.ViewerV2;
    internal bool PublicCabinet => Public && ViewerV2;
    internal bool IsOwnerDid(string did) =>
        ViewerV2 && OwnerDid.Length > 0 && string.Equals(OwnerDid, did, StringComparison.Ordinal);

    internal static Deployment Read(IConfiguration config)
    {
        var mode = config["DeploymentMode"] ?? "Local";
        var auth = config["AuthenticationMode"];
        var publicOrigin = config["PublicOrigin"];
        var landingOrigin = config["LandingOrigin"];

        if (mode == "Local")
        {
            if (auth is not null and not "LocalTest" || publicOrigin is not null and not local || landingOrigin is not null and not local)
                throw new InvalidOperationException("Недопустимая конфигурация локального режима.");
            var effective = config["LocalOrigin"] ?? local;
            if (!IsLocalOrigin(effective) && !IsPrivateNetworkOrigin(effective, config))
                throw new InvalidOperationException("Недопустимый локальный адрес.");
            if (HasAgentValues(config.GetSection("PublicAgents")))
                throw new InvalidOperationException("Публичные агенты недопустимы в локальном режиме.");
            return new(false, AuthenticationKind.LocalTest, effective, effective, ReadLocalAgents(config), 1800);
        }

        if (mode != "Public")
            throw new InvalidOperationException("Неизвестный режим развёртывания.");

        if (config["ASPNETCORE_FORWARDEDHEADERS_ENABLED"]?.Equals("true", StringComparison.OrdinalIgnoreCase) == true)
            throw new InvalidOperationException("Доверять forwarded-заголовкам в публичном режиме запрещено.");

        if (auth == "Disabled")
        {
            if (HasAgentValues(config.GetSection("PublicAgents")))
                throw new InvalidOperationException("Публичные агенты недопустимы без входа.");
            if (!IsPublicOrigin(publicOrigin, out var host, allowIp: true) ||
                landingOrigin is not null && !string.Equals(landingOrigin, publicOrigin, StringComparison.Ordinal) ||
                !AllowedHostsMatch(config["AllowedHosts"], [host, "localhost"]))
                throw new InvalidOperationException("Недопустимая конфигурация публикации.");
            return new(true, AuthenticationKind.Disabled, publicOrigin!, publicOrigin!, [], 1800);
        }

        if (auth != "ViewerV2")
            throw new InvalidOperationException("Публичный режим требует AuthenticationMode=ViewerV2 или Disabled.");

        if (!IsPublicOrigin(publicOrigin, out var cabinetHost) ||
            !IsPublicOrigin(landingOrigin, out var landingHost) ||
            string.Equals(cabinetHost, landingHost, StringComparison.OrdinalIgnoreCase) ||
            !AllowedHostsMatch(config["AllowedHosts"], [cabinetHost, landingHost, "localhost"]))
            throw new InvalidOperationException("Недопустимые PublicOrigin, LandingOrigin или AllowedHosts.");

        if (HasAgentValues(config.GetSection("LocalAgents")))
            throw new InvalidOperationException("LocalAgents недопустимы в публичном режиме.");
        if (!int.TryParse(config["SessionTtlSeconds"] ?? "1800", out var sessionTtl) || sessionTtl is < 300 or > 86400)
            throw new InvalidOperationException("SessionTtlSeconds должен быть в диапазоне 300..86400.");

        var agents = ReadPublicAgents(config);
        var configuredOwner = config["OwnerDid"]?.Trim() ?? string.Empty;
        var ownerDid = configuredOwner.Length == 0 ? agents[0].Did : configuredOwner;
        using (var ownerKey = Viewer.TryImportDid(ownerDid))
        {
            if (ownerKey is null)
                throw new InvalidOperationException("Недопустимый DID владельца узла.");
        }
        if (!agents.Any(agent => string.Equals(agent.Did, ownerDid, StringComparison.Ordinal)))
            throw new InvalidOperationException("Владелец узла должен входить через подтверждённого агента из PublicAgents.");
        return new(true, AuthenticationKind.ViewerV2, publicOrigin!, landingOrigin!, agents, sessionTtl, ownerDid);
    }

    private static bool IsPublicOrigin(string? value, out string host, bool allowIp = false)
    {
        host = string.Empty;
        if (string.IsNullOrWhiteSpace(value) || value != value.Trim() ||
            !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback || uri.UserInfo != "" ||
            !uri.IsDefaultPort || uri.PathAndQuery != "/" || uri.Fragment != "" || uri.IsUnc ||
            string.IsNullOrEmpty(uri.Host) || !allowIp && IPAddress.TryParse(uri.Host, out _))
            return false;
        var expected = "https://" + uri.IdnHost;
        if (!string.Equals(value, expected, StringComparison.Ordinal)) return false;
        host = uri.IdnHost;
        return true;
    }

    private static bool AllowedHostsMatch(string? configured, IReadOnlyList<string> expected)
    {
        if (string.IsNullOrWhiteSpace(configured)) return false;
        var actual = configured.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (actual.Length != expected.Count) return false;
        return expected.All(host => actual.Contains(host, StringComparer.OrdinalIgnoreCase)) &&
               actual.Distinct(StringComparer.OrdinalIgnoreCase).Count() == actual.Length;
    }

    private static bool HasAgentValues(IConfigurationSection section) =>
        section.GetChildren().Any(item =>
            item.GetChildren().Any(value => !string.IsNullOrWhiteSpace(value.Value)));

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

    private static IReadOnlyList<AgentHint> ReadLocalAgents(IConfiguration config)
    {
        var configured = config.GetSection("LocalAgents").GetChildren().ToArray();
        if (configured.Length == 0) return [];
        var agents = new List<AgentHint>(configured.Length);
        foreach (var item in configured)
        {
            var name = item["Name"]?.Trim();
            var url = item["Url"]?.Trim();
            if (string.IsNullOrWhiteSpace(name) || !Viewer.TryAgentOrigin(url, out var origin))
                throw new InvalidOperationException("Недопустимый локальный агент.");
            agents.Add(new(name, origin, string.Empty));
        }
        return agents;
    }

    private static IReadOnlyList<AgentHint> ReadPublicAgents(IConfiguration config)
    {
        var configured = config.GetSection("PublicAgents").GetChildren()
            .Where(item => item.GetChildren().Any(value => !string.IsNullOrWhiteSpace(value.Value))).ToArray();
        if (configured.Length == 0)
            throw new InvalidOperationException("Для публичного входа нужен хотя бы один подтверждённый агент.");
        var agents = new List<AgentHint>(configured.Length);
        var origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var dids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in configured)
        {
            var name = item["Name"]?.Trim();
            var url = item["Url"]?.Trim();
            var did = item["Did"]?.Trim();
            var didValue = did ?? string.Empty;
            var legacy = bool.TryParse(item["LegacyV1"], out var legacyValue) && legacyValue;
            using var key = didValue.Length == 0 ? null : Viewer.TryImportDid(didValue);
            if (string.IsNullOrWhiteSpace(name) || name.Length > 200 || name.Any(char.IsControl) ||
                !Viewer.TryAgentOrigin(url, out var origin) || key is null)
                throw new InvalidOperationException("Недопустимый подтверждённый агент публичного входа.");
            if (!origins.Add(origin))
                throw new InvalidOperationException("Адреса подтверждённых агентов должны быть уникальны.");
            if (!dids.Add(didValue))
                throw new InvalidOperationException("DID подтверждённых агентов должны быть уникальны.");
            agents.Add(new(name!, origin, didValue, legacy));
        }
        return agents;
    }
}
