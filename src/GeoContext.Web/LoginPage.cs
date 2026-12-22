using System.Net;

namespace GeoContext;

internal static class LoginPage
{
    internal static string Html(IReadOnlyList<AgentHint> agents, string? error = null, string? entered = null)
    {
        var items = string.Join("", agents.Select(a =>
            $"<li><a class=\"agent\" href=\"/api/v1/session/login?agent={Uri.EscapeDataString(a.Url)}\">" +
            $"<span class=\"agent-text\"><span class=\"agent-name\">{WebUtility.HtmlEncode(a.Name)}</span>" +
            $"<span class=\"agent-url\">{WebUtility.HtmlEncode(a.Url)}</span></span>" +
            "<span class=\"agent-action\">Войти</span></a></li>"));
        var configured = agents.Count == 0 ? "" : $"<h2>Настроенные агенты</h2><ul>{items}</ul>";
        var alert = string.IsNullOrWhiteSpace(error) ? "" :
            $"<p class=\"error\" role=\"alert\">{WebUtility.HtmlEncode(error)}</p>";
        var value = entered is null ? "" : $" value=\"{WebUtility.HtmlEncode(entered)}\"";
        return $$"""
            <!doctype html>
            <html lang="ru">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Вход в Геоконтекст</title>
            <style>
            :root { color-scheme: light dark; font-family: "Segoe UI", system-ui, -apple-system, sans-serif; }
            * { box-sizing: border-box; }
            body { margin: 0; min-height: 100vh; display: grid; place-items: center; padding: 24px; background: #f3f5f5; color: #23332f; font-size: 14px; line-height: 1.45; }
            main { width: min(100%, 480px); padding: 28px; background: #fff; border: 1px solid #d7dede; border-radius: 10px; box-shadow: 0 6px 18px rgb(24 44 38 / 9%); }
            .brand { margin: 0 0 18px; color: #08694f; font-size: 13px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; }
            h1 { margin: 0 0 8px; font-size: 22px; line-height: 1.2; }
            h2 { margin: 20px 0 10px; font-size: 15px; }
            p { margin: 0 0 18px; color: #596964; }
            .error { padding: 10px 12px; border: 1px solid #c85d5d; border-radius: 8px; color: #8b2424; background: #fff1f1; }
            ul { list-style: none; margin: 0; padding: 0; display: grid; gap: 10px; }
            .agent { display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 13px 15px; border: 1px solid #d7dede; border-radius: 8px; background: #f6f8f8; color: inherit; text-decoration: none; transition: border-color .15s ease, background .15s ease; }
            .agent:hover, .agent:focus-visible { border-color: #08694f; background: #e7efec; outline: none; }
            .agent-text { display: grid; gap: 2px; min-width: 0; }
            .agent-name { font-size: 15px; font-weight: 600; }
            .agent-url { overflow-wrap: anywhere; color: #596964; font-size: 12px; }
            .agent-action { flex: none; padding: 6px 12px; border-radius: 6px; background: #08694f; color: #fff; font-weight: 600; }
            form { display: grid; gap: 10px; }
            label { font-weight: 600; }
            input { width: 100%; padding: 10px 12px; border: 1px solid #c6d2ce; border-radius: 8px; background: #fff; color: inherit; font: inherit; }
            button { padding: 10px 14px; border: 0; border-radius: 8px; background: #08694f; color: #fff; font: inherit; font-weight: 600; cursor: pointer; }
            .note { margin: 16px 0 0; font-size: 12px; }
            @media (prefers-color-scheme: dark) {
              body { background: #111816; color: #e2ece8; }
              main { background: #18211e; border-color: #2e3c37; box-shadow: 0 8px 24px rgb(0 0 0 / 35%); }
              .brand { color: #6cc5a6; }
              p, .agent-url { color: #98aaa4; }
              .agent { background: #151d1a; border-color: #2e3c37; }
              .agent:hover, .agent:focus-visible { background: #24342f; border-color: #6cc5a6; }
              .error { border-color: #b96b6b; color: #ffd6d6; background: #3a1f1f; }
              input { background: #111816; border-color: #2e3c37; color: #e2ece8; }
              button { background: #6cc5a6; color: #10241d; }
            }
            </style>
            </head>
            <body>
            <main>
            <div class="brand">Геоконтекст</div>
            <h1>Вход в кабинет</h1>
            {{alert}}
            {{configured}}
            <h2>Другой агент</h2>
            <p>Укажите ссылку на подтверждённого агента Cybercore, например https://имя.hub.cybercore-hub.ru/.</p>
            <form method="get" action="/api/v1/session/login">
            <label for="agent">Адрес агента</label>
            <input id="agent" name="agent" type="url" required autocomplete="url" placeholder="https://имя.hub.cybercore-hub.ru/"{{value}}>
            <button type="submit">Войти через агента</button>
            </form>
            <p class="note">Вход выполняется по протоколу VIEWER-ASSERTION/2. Пароль агента на узел не передаётся.</p>
            </main>
            </body>
            </html>
            """;
    }
}
