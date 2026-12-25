namespace GeoContext;

internal sealed record StoragePaths(string Data, string Keys, string Audit)
{
    internal static StoragePaths Read(IConfiguration config)
    {
        var root = Environment.GetEnvironmentVariable("GEOCONTEXT_DATA_ROOT") ?? config["Storage:Root"];
        static string Resolve(IConfiguration config, string env, string key, string fallback)
        {
            var value = Environment.GetEnvironmentVariable(env) ?? config[key];
            return string.IsNullOrWhiteSpace(value) ? fallback : value;
        }
        var data = Resolve(config, "GEOCONTEXT_DATA_DIR", "Storage:Data",
            string.IsNullOrWhiteSpace(root) ? "/data" : Path.Combine(root, "data"));
        var keys = Resolve(config, "GEOCONTEXT_KEYS_DIR", "Storage:Keys",
            string.IsNullOrWhiteSpace(root) ? "/keys" : Path.Combine(root, "keys"));
        var audit = Resolve(config, "GEOCONTEXT_AUDIT_DIR", "Storage:Audit",
            string.IsNullOrWhiteSpace(root) ? "/audit" : Path.Combine(root, "audit"));
        return new(data, keys, audit);
    }

    internal void EnsureCreated()
    {
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Keys);
        Directory.CreateDirectory(Audit);
    }
}
