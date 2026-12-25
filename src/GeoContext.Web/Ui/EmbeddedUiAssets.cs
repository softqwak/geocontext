using System.Reflection;

namespace GeoContext;

/// <summary>Самодостаточные стили и сценарий встроенного интерфейса, встроенные в сборку приложения.</summary>
internal static class EmbeddedUiAssets
{
    private static string Load(string name)
    {
        using var stream = typeof(EmbeddedUiAssets).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("Не найден встроенный ресурс интерфейса: " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Таблица стилей интерфейса.</summary>
    internal static string Css { get; } = Load("GeoContext.Web.Assets.ui.css");

    /// <summary>Клиентский сценарий интерфейса.</summary>
    internal static string Js { get; } = Load("GeoContext.Web.Assets.ui.js");

    /// <summary>Регистрирует маршруты статики интерфейса независимо от рабочего каталога процесса.</summary>
    /// <param name="app">Приложение ASP.NET Core.</param>
    internal static void MapEmbeddedUiAssets(this WebApplication app)
    {
        app.MapGet("/ui.css", () => Results.Text(Css, "text/css; charset=utf-8"));
        app.MapGet("/ui.js", () => Results.Text(Js, "text/javascript; charset=utf-8"));
    }
}
