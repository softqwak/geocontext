using Microsoft.EntityFrameworkCore;

namespace GeoContext;

/// <summary>События с постоянными идентификаторами для сопоставления журналов.</summary>
public enum AuditEvent
{
    /// <summary>Начата попытка входа.</summary>
    LoginStarted = 1100,
    /// <summary>Создана сессия.</summary>
    SignedIn = 1101,
    /// <summary>Завершена сессия.</summary>
    SignedOut = 1102,
    /// <summary>Получено неподтверждённое утверждение.</summary>
    InvalidAssertion = 1401,
    /// <summary>Попытка просрочена или не принадлежит браузеру.</summary>
    InvalidState = 1402,
    /// <summary>Одноразовое значение уже погашено.</summary>
    Replay = 1403,
    /// <summary>Нарушена политика источника запроса.</summary>
    WrongOrigin = 1404,
    /// <summary>Нет действующей сессии.</summary>
    NoSession = 1405,
    /// <summary>Адрес агента отклонён.</summary>
    InvalidAgent = 1406,
    /// <summary>Ошибка формата запроса.</summary>
    BadRequest = 1407,
    /// <summary>Отклонён неподдерживаемый протокол входа.</summary>
    UnsupportedProtocol = 1408,
    /// <summary>Превышен лимит запросов.</summary>
    RateLimited = 1409,
    /// <summary>Неизвестный агент запросил подключение к узлу.</summary>
    AgentRequested = 1410,
    /// <summary>Агент добавлен в доверенные через кабинет.</summary>
    AgentTrusted = 1204,
    /// <summary>Доверенный агент удалён через кабинет.</summary>
    AgentRemoved = 1205,
    /// <summary>Изменена политика автоматического доверия агентам.</summary>
    AgentPolicyChanged = 1206,
    /// <summary>Сохранён ключ внешнего LLM.</summary>
    LlmKeySet = 1201,
    /// <summary>Удалён ключ внешнего LLM.</summary>
    LlmKeyRemoved = 1202,
    /// <summary>Создан новый постоянный ключ узла.</summary>
    ServiceKeyCreated = 1203
}

/// <summary>Доступное владельцу действие без внутренних данных аудита.</summary>
/// <param name="Time">Время UTC.</param>
/// <param name="Action">Вид действия.</param>
public record ActivityItem(DateTime Time, string Action);

internal record Entry(long Id, DateTime Time, AuditEvent Code, string Trace, string? Subject);

/// <summary>Отдельная база аудита узла без копий подписей и сетевых запросов.</summary>
/// <param name="options">Настройки базы аудита.</param>
public sealed class AuditStore(DbContextOptions<AuditStore> options) : DbContext(options)
{
    /// <inheritdoc/>
    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.Entity<Entry>().HasIndex(x => new { x.Subject, x.Id });
    }

    /// <summary>Сохраняет событие с минимальным набором полей.</summary>
    /// <param name="code">Зарегистрированный тип события.</param>
    /// <param name="trace">Идентификатор, созданный сервером.</param>
    /// <param name="subject">DID только после подтверждения личности.</param>
    public void Record(AuditEvent code, string trace, string? subject = null)
    {
        Add(new Entry(0, DateTime.UtcNow, code, trace, subject));
        SaveChanges();
    }

    /// <summary>Выбирает до 50 последних успешных действий текущей сессии и её владельца.</summary>
    /// <param name="owner">Текущая проверенная сессия.</param>
    /// <returns>Действия владельца от новых к старым.</returns>
    public ActivityItem[] History(Ticket owner) =>
        Set<Entry>().Where(x => x.Subject == owner.Subject &&
            (x.Code == AuditEvent.SignedIn || x.Code == AuditEvent.SignedOut))
            .OrderByDescending(x => x.Id).Take(50).AsEnumerable()
            .Select(x => new ActivityItem(DateTime.SpecifyKind(x.Time, DateTimeKind.Utc), x.Code.ToString()))
            .ToArray();
}
