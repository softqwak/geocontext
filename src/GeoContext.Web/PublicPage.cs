using System.Net;

namespace GeoContext;

/// <summary>Информационная страница публичного узла без входа и рабочих разделов.</summary>
internal static class PublicPage
{
    /// <summary>Формирует самостоятельную HTML-страницу с идентификатором узла.</summary>
    /// <param name="did">Постоянный идентификатор сервиса.</param>
    /// <returns>Разметка страницы без внешних ресурсов и сценариев.</returns>
    internal static string Html(string did) => $$"""
        <!doctype html>
        <html lang="ru">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Публичный узел · Геоконтекст</title>
        <style>
        :root { color-scheme: light dark; }
        body { margin: 0; font: 16px/1.6 system-ui, sans-serif; background: #f4f6f4; color: #1d2420; }
        main { max-width: 42rem; margin: 0 auto; padding: 2rem 1.25rem; }
        header { margin-bottom: 1.5rem; font-weight: 600; }
        h1 { font-size: 1.6rem; line-height: 1.25; }
        .lead { color: #43524a; }
        section { margin: 1.5rem 0; padding: 1rem; border: 1px solid #ccd6d0; border-radius: 4px; }
        code { display: block; margin-top: .35rem; overflow-wrap: anywhere; }
        a { color: #1f6b4f; }
        footer { margin-top: 2rem; color: #5d6b63; font-size: .9rem; }
        @media (prefers-color-scheme: dark) {
          body { background: #151917; color: #e6ece8; }
          .lead, footer { color: #a7b4ad; }
          section { border-color: #34423b; }
          a { color: #7fd0a8; }
        }
        </style>
        </head>
        <body>
        <main>
        <header>◎ Геоконтекст</header>
        <h1>Что означает расположение объекта?</h1>
        <p class="lead">Геоконтекст — открытый проект для исследования пространственных связей и их значения по документам и картам.</p>
        <section>
        <b>Идентификатор узла</b>
        <code>{{WebUtility.HtmlEncode(did)}}</code>
        </section>
        <p>Сейчас доступна только эта страница. Вход через Cybercore откроется после обновления протокола. Анализ геометрий находится в разработке.</p>
        <a href="https://github.com/softqwak/geocontext">Исходный код и документация</a>
        <footer>Cybercore / Публичный узел</footer>
        </main>
        </body>
        </html>
        """;
}
