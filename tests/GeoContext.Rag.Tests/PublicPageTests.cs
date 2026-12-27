using Xunit;

namespace GeoContext.Rag.Tests;

/// <summary>Проверки публичной витрины: содержание, ссылки, безопасность и экранирование DID.</summary>
public class PublicPageTests
{
    private const string SampleDid = "did:cybercore:example-node-key";

    /// <summary>Витрина остаётся самостоятельным документом без сценариев и внешних ресурсов.</summary>
    [Fact]
    public void ShowcaseIsSelfContained()
    {
        var html = PublicPage.Html(SampleDid);

        Assert.StartsWith("<!doctype html>", html);
        Assert.Contains("<html lang=\"ru\">", html);
        Assert.Contains("name=\"viewport\"", html);
        Assert.Contains("name=\"description\"", html);
        Assert.Contains("rel=\"canonical\" href=\"https://geocontext.ru/\"", html);
        Assert.Contains("prefers-color-scheme: dark", html);
        Assert.Contains("prefers-reduced-motion: reduce", html);
        Assert.Contains("id=\"features\"", html);
        Assert.Contains("class=\"brand-mark\"", html);
        Assert.Contains("M12.83 2.18", html);
        Assert.DoesNotContain("◎", html);
        Assert.DoesNotContain("<nav", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("id=\"links\"", html);
        Assert.DoesNotContain("trust-bar", html);
        Assert.DoesNotContain("link-grid", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<form", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<link rel=\"stylesheet\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@import", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("url(http", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick=", html, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Витрина даёт интерактив и анимированные схемы без сценариев.</summary>
    [Fact]
    public void ShowcaseHasScriptlessInteractivity()
    {
        var html = PublicPage.Html(SampleDid);

        Assert.Contains("id=\"theme-auto\"", html);
        Assert.Contains("id=\"theme-light\"", html);
        Assert.Contains("id=\"theme-dark\"", html);
        Assert.Contains("for=\"theme-dark\"", html);
        Assert.Contains("id=\"demo-map\"", html);
        Assert.Contains("id=\"demo-docs\"", html);
        Assert.Contains("id=\"demo-report\"", html);
        Assert.Contains("for=\"demo-report\"", html);
        Assert.Contains("panel-docs doc-panel", html);
        Assert.Contains("panel-report rp-panel", html);
        Assert.Contains("class=\"visual-stage\"", html);
        Assert.Contains("class=\"mini-doc\"", html);
        Assert.Contains("class=\"mini-report\"", html);
        Assert.Contains("animation: docScan", html);
        Assert.Contains("animation: drawCheck", html);
        Assert.Contains("animation-timeline: scroll(root)", html);
        Assert.Contains("animation-timeline: view()", html);
        Assert.Contains("prefers-reduced-motion: no-preference", html);
    }

    /// <summary>Удержание кнопки кабинета постепенно возвращает цвет элементам витрины без сценариев.</summary>
    [Fact]
    public void ShowcaseCabinetHoldRestoresColorsScriptlessly()
    {
        var html = PublicPage.Html(SampleDid);

        Assert.Contains("btn-cabinet", html);
        Assert.Contains(":root:has(.btn-cabinet:active)", html);
        Assert.Contains("@property --bg", html);
        Assert.Contains("@property --parcel", html);
        Assert.Contains(":root:has(#theme-dark:checked):has(.btn-cabinet:active)", html);
        Assert.Contains("--grad-3: #16a34a", html);
        Assert.Contains("--grad-3: #67d3e8", html);
        Assert.Contains("--tint-1: #7cb8ff", html);
        Assert.Contains(".map-card:hover", html);
        Assert.Contains(".visual-card:hover", html);
        Assert.Contains("transition-duration: 1.15s; transition-delay: .55s", html);
        Assert.Contains("transition-duration: 1.5s", html);
        Assert.Contains("transition-delay: .3s", html);
        Assert.Contains("@keyframes sectionBloom", html);
        Assert.Contains("animation: sectionBloom linear both", html);
        Assert.Contains(".hero:hover::before", html);
        Assert.Contains(".hero:active::before", html);
        Assert.Contains(".map-card .doc-row:hover", html);
        Assert.Contains("1.1s cubic-bezier(.22, 1, .36, 1)", html);
        Assert.Contains("prefers-reduced-motion: reduce", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("onclick=", html, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Идентификатор узла экранируется и выводится в витрине один раз.</summary>
    [Fact]
    public void NodeDidIsEncodedAndShownOnce()
    {
        var html = PublicPage.Html("did:test<&>\"");

        Assert.Contains("did:test&lt;&amp;&gt;&quot;", html);
        Assert.Equal(1, Count(html, "did:test&lt;&amp;&gt;&quot;"));
        Assert.DoesNotContain("<did:test", html);

        var plain = PublicPage.Html(SampleDid);
        Assert.Equal(1, Count(plain, SampleDid));
    }

    /// <summary>Витрина сразу ведёт к документации, кабинету и регистрации агента на хабе.</summary>
    [Fact]
    public void ShowcaseDescribesProductAndLinks()
    {
        var html = PublicPage.Html(SampleDid);

        Assert.Contains("https://geocontext.ru/docs/", html);
        Assert.True(Count(html, "https://geocontext.ru/docs/") >= 3);
        Assert.Contains("Документация", html);
        Assert.Contains("https://app.geocontext.ru/", html);
        Assert.Contains("https://github.com/softqwak/geocontext", html);
        Assert.Contains("https://github.com/softqwak/geocontext-distribution", html);
        Assert.Contains("https://github.com/softqwak/geocontext/tree/main/docs", html);
        Assert.Contains("https://qwak.space/join", html);
        Assert.Contains("Зарегистрировать агента на хабе", html);
        Assert.True(Count(html, "https://qwak.space/join") >= 2);
        Assert.DoesNotContain("releases/tag/local-agent", html);
        Assert.DoesNotContain("Скачать локального агента", html);
        Assert.DoesNotContain("Локальный агент", html);
        Assert.Contains("Карта и документы —", html);
        Assert.Contains("проверяемый вывод", html);
        Assert.DoesNotContain("Что означает", html);
        Assert.DoesNotContain("расположение объекта", html);
        Assert.Contains("VIEWER-ASSERTION/2", html);
        Assert.Contains("P-256", html);
        Assert.Contains("MIT", html);
        Assert.Contains("https://app.geocontext.ru/auth/callback", html);
        Assert.DoesNotContain("Куда перейти", html);
        Assert.DoesNotContain("Как это работает", html);
        Assert.DoesNotContain("Сейчас доступна только эта страница", html);
        Assert.DoesNotContain("Вход через Cybercore откроется после обновления протокола", html);
    }

    private static int Count(string text, string value)
    {
        var count = 0;
        for (var index = 0; (index = text.IndexOf(value, index, StringComparison.Ordinal)) >= 0; index += value.Length)
            count++;
        return count;
    }
}
