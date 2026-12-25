using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.DataProtection;

internal sealed class ProtectedLlmKeyStore(IDataProtectionProvider protection, IAccountSettingsStore settings) : ILlmKeyStore
{
    private const string SettingKey = "llm.key";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly IDataProtector protector = protection.CreateProtector("geocontext.llm-key.v1");

    private sealed record Envelope(string Provider, string? Model, DateTimeOffset UpdatedAt, string Ciphertext);

    private Envelope? Read()
    {
        var stored = settings.Get(SettingKey);
        if (stored == null) return null;
        try { return JsonSerializer.Deserialize<Envelope>(stored.Body, Json); }
        catch (JsonException) { return null; }
    }

    public AccountLlmKeyStatus GetStatus()
    {
        var envelope = Read();
        return envelope == null
            ? new AccountLlmKeyStatus(false, null, null, null)
            : new AccountLlmKeyStatus(true, envelope.Provider, envelope.Model, envelope.UpdatedAt);
    }

    public string? GetSecret()
    {
        var envelope = Read();
        if (envelope == null) return null;
        try
        {
            var protectedBytes = Convert.FromBase64String(envelope.Ciphertext);
            return Encoding.UTF8.GetString(protector.Unprotect(protectedBytes));
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }

    public void Save(string provider, string? model, string apiKey, DateTimeOffset updatedAt, string actorDid)
    {
        var ciphertext = Convert.ToBase64String(protector.Protect(Encoding.UTF8.GetBytes(apiKey)));
        var envelope = new Envelope(provider, model, updatedAt, ciphertext);
        var previous = settings.Get(SettingKey);
        settings.Save(new StoredAccountSetting(SettingKey, (previous?.Version ?? 0) + 1,
            JsonSerializer.Serialize(envelope, Json), updatedAt));
    }

    public void Delete() => settings.Delete(SettingKey);
}
