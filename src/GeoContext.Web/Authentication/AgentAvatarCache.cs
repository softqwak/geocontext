using System.Collections.Concurrent;

namespace GeoContext;

/// <summary>
/// Кэширует аватары агентов из публичных кибервизиток, чтобы не запрашивать визитку
/// на каждый показ шапки кабинета и страницы входа. Ошибки сети и отсутствие аватара
/// также кэшируются на короткое время; наружу всегда возвращается null, если аватар недоступен.
/// </summary>
internal sealed class AgentAvatarCache
{
    private static readonly TimeSpan SuccessTtl = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan FailureTtl = TimeSpan.FromMinutes(1);

    private readonly IAgentDiscovery discovery;
    private readonly TimeProvider time;
    private readonly ConcurrentDictionary<string, Entry> entries = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> gates = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Создаёт кэш поверх обнаружения публичных данных агента.</summary>
    /// <param name="discovery">Получение кибервизитки агента.</param>
    /// <param name="time">Источник времени для проверки срока жизни записей.</param>
    public AgentAvatarCache(IAgentDiscovery discovery, TimeProvider? time = null)
    {
        this.discovery = discovery;
        this.time = time ?? TimeProvider.System;
    }

    /// <summary>Возвращает data URL аватара агента или null, если аватар недоступен.</summary>
    /// <param name="origin">Канонический HTTPS-origin агента.</param>
    /// <param name="cancellationToken">Токен отмены запроса.</param>
    public async Task<string?> GetAsync(string origin, CancellationToken cancellationToken = default)
    {
        if (!Viewer.TryAgentOrigin(origin, out var canonical)) return null;
        if (entries.TryGetValue(canonical, out var cached) && cached.ExpiresAt > time.GetUtcNow())
            return cached.Avatar;
        var gate = gates.GetOrAdd(canonical, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            if (entries.TryGetValue(canonical, out cached) && cached.ExpiresAt > time.GetUtcNow())
                return cached.Avatar;
            DiscoveredAgent? discovered = null;
            try
            {
                discovered = await discovery.DiscoverAsync(canonical, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception)
            {
                // Недоступный агент не должен ломать загрузку сеанса или экран входа.
            }
            var ttl = discovered is null ? FailureTtl : SuccessTtl;
            entries[canonical] = new Entry(discovered?.Avatar, time.GetUtcNow() + ttl);
            return discovered?.Avatar;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Параллельно получает аватары для списка origin агентов.</summary>
    /// <param name="origins">Канонические HTTPS-origin агентов.</param>
    /// <param name="cancellationToken">Токен отмены запроса.</param>
    public Task<string?[]> GetManyAsync(IEnumerable<string> origins, CancellationToken cancellationToken = default) =>
        Task.WhenAll(origins.Select(origin => GetAsync(origin, cancellationToken)));

    private readonly record struct Entry(string? Avatar, DateTimeOffset ExpiresAt);
}
