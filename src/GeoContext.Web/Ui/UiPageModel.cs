using System.Security.Cryptography;
using System.Text.Json;
using GeoContext;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace GeoContext.Pages;

/// <summary>Общая основа страниц встроенного интерфейса: сессия, доступ и прикладные сервисы.</summary>
internal abstract class UiPageModel : PageModel
{
    /// <summary>Создаёт модель с общими сервисами API.</summary>
    protected UiPageModel(Store db, Deployment deployment, FoundationService foundation,
        KnowledgeService knowledge, IResearchStore research, PublicAgentDirectory directory, RagSettings ragSettings)
    {
        Db = db;
        Deployment = deployment;
        Foundation = foundation;
        Knowledge = knowledge;
        Research = research;
        Directory = directory;
        RagSettings = ragSettings;
    }

    /// <summary>Контекст базы данных.</summary>
    protected Store Db { get; }
    /// <summary>Параметры развёртывания.</summary>
    public Deployment Deployment { get; }
    /// <summary>Общий сервис информационных объектов.</summary>
    protected FoundationService Foundation { get; }
    /// <summary>Общий сервис документов и RAG.</summary>
    protected KnowledgeService Knowledge { get; }
    /// <summary>Журнал версий RAG.</summary>
    protected IResearchStore Research { get; }
    /// <summary>Реестр доверенных агентов.</summary>
    protected PublicAgentDirectory Directory { get; }
    /// <summary>Настройки RAG.</summary>
    public RagSettings RagSettings { get; }

    /// <summary>Текущая сессия, если она действительна и DID доверен.</summary>
    public Ticket? Ticket { get; protected set; }
    /// <summary>Отображаемое имя агента текущей сессии.</summary>
    public string? AgentName { get; protected set; }
    /// <summary>Признак подтверждённой сессии.</summary>
    public bool IsAuthenticated => Ticket is not null;
    /// <summary>DID сервиса для подписи callback.</summary>
    public string ServiceDid => HttpContext.RequestServices.GetService<ViewerV2Signer>()?.Did ?? string.Empty;
    /// <summary>Сообщение об ошибке формы.</summary>
    public string? Error { get; set; }

    /// <summary>Читает сессию из cookie с учётом актуального доверия к DID.</summary>
    protected Ticket? LoadTicket()
    {
        var token = HttpContext.Request.Cookies[ViewerEndpoints.SessionCookie];
        var ticket = Db.Read(token, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        if (ticket is null) return null;
        if (Deployment.Public && Deployment.ViewerV2 && !Directory.AllowsSession(ticket.Subject)) return null;
        return ticket;
    }

    /// <summary>Загружает сессию в свойство Ticket.</summary>
    protected bool LoadSession()
    {
        Ticket = LoadTicket();
        AgentName = Ticket is null ? null : Directory.FindName(Ticket.Subject);
        HttpContext.Items["ui-authenticated"] = Ticket is not null;
        HttpContext.Items["ui-subject"] = Ticket?.Subject;
        HttpContext.Items["ui-agent-name"] = AgentName;
        return Ticket is not null;
    }

    /// <summary>Находит RAG-запуски владельца от новых к старым без изменения состояния.</summary>
    protected IReadOnlyList<UiRunItem> RecentRagRuns(int count)
    {
        if (Ticket is null) return [];
        return Research.Read(Ticket.Subject)
            .Where(row => row.Kind == Kind.Run && row.Execution is { Method: "rag" })
            .OrderByDescending(row => row.Created)
            .Take(count)
            .Select(row =>
            {
                var report = Knowledge.GetReport(Ticket, row.Key);
                return new UiRunItem(row.Key, report?.Question ?? row.Text, report?.Parameters, report?.Failure,
                    report?.Answer, report?.Result, row.Created);
            })
            .ToArray();
    }

    /// <summary>Ищет RAG-запуск по точному адресу с проверкой прав владельца.</summary>
    protected RagReport? GetRagReport(Address key) =>
        Ticket is null ? null : Knowledge.GetReport(Ticket, key);

    /// <summary>Доступные исследования без побочного создания синтетического набора.</summary>
    protected IReadOnlyList<ObjectView> VisibleResearch(int limit = 50)
    {
        if (Ticket is null) return [];
        return Foundation.ListResearch(Ticket.Subject, null, "accessible", null, limit, ensureSeed: false).Items;
    }

    /// <summary>Документы владельца для формы вопроса.</summary>
    protected IReadOnlyList<DocumentView> VisibleDocuments()
    {
        if (Ticket is null) return [];
        return Knowledge.ListDocuments(Ticket);
    }

    /// <summary>Форматирует дату для интерфейса.</summary>
    public static string FormatDate(DateTimeOffset value) => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
    /// <summary>Сокращает DID для компактного отображения.</summary>
    public static string ShortDid(string? did) =>
        string.IsNullOrEmpty(did) ? "" : did.Length <= 28 ? did : did[..18] + "…" + did[^6..];
    /// <summary>Читает понятный заголовок материала.</summary>
    public static string ViewTitle(ObjectView view)
    {
        if (view.Content.ValueKind == JsonValueKind.Object &&
            view.Content.TryGetProperty("title", out var title) && title.ValueKind == JsonValueKind.String)
            return title.GetString() ?? view.Key.Id.ToString();
        if (view.Content.ValueKind == JsonValueKind.Object &&
            view.Content.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
            return text.GetString() ?? view.Key.Id.ToString();
        return view.Key.Id.ToString();
    }

    /// <summary>Разбирает адрес документа из формы: guid:version, guid/version или JSON.</summary>
    public static bool TryParseAddress(string? value, out Address address)
    {
        address = default;
        if (string.IsNullOrWhiteSpace(value)) return false;
        var raw = value.Trim();
        if (raw.StartsWith('{'))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<Address>(raw,
                    new JsonSerializerOptions(JsonSerializerDefaults.Web));
                if (parsed.Id != Guid.Empty && parsed.Version.IsValid && !parsed.Version.IsUuid)
                {
                    address = parsed;
                    return true;
                }
            }
            catch (JsonException) { }
            return false;
        }
        var parts = raw.Split([':', '/', ' '], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 2 && Guid.TryParse(parts[0], out var id) && int.TryParse(parts[1], out var version) &&
            id != Guid.Empty && version > 0)
        {
            address = new Address(id, version);
            return true;
        }
        return false;
    }

    /// <summary>Преобразует Guid в строку без исключений.</summary>
    public static string GuidText(Guid id) => id.ToString();
}

/// <summary>Краткая карточка RAG-запуска для списков интерфейса.</summary>
/// <param name="Key">Адрес запуска.</param>
/// <param name="Question">Исходный вопрос.</param>
/// <param name="Parameters">Параметры запуска.</param>
/// <param name="Failure">Причина сбоя.</param>
/// <param name="Answer">Ответ.</param>
/// <param name="Result">Адрес результата.</param>
/// <param name="Created">Время создания.</param>
internal sealed record UiRunItem(Address Key, string Question, JsonElement? Parameters, string? Failure,
    string? Answer, Address? Result, DateTimeOffset Created);

/// <summary>Вопрос исследования с доступными материалами для страницы просмотра.</summary>
/// <param name="Question">Версия вопроса.</param>
/// <param name="Text">Текст вопроса.</param>
/// <param name="Materials">Доступные версии материалов.</param>
/// <param name="Statements">Утверждения-контексты.</param>
internal sealed record UiQuestionItem(ObjectView Question, string Text, IReadOnlyList<ObjectView> Materials,
    IReadOnlyList<StatementContext> Statements);
