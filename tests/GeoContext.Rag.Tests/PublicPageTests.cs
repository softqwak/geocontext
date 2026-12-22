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
        Assert.Contains("id=\"how\"", html);
        Assert.Contains("id=\"principles\"", html);
        Assert.Contains("id=\"status\"", html);
        Assert.Contains("id=\"faq\"", html);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<form", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<link rel=\"stylesheet\"", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("@import", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("url(http", html, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>Витрина ведёт в кабинет, репозитории и честно указывает статус возможностей.</summary>
    [Fact]
    public void ShowcaseDescribesProductAndLinks()
    {
        var html = PublicPage.Html(SampleDid);

        Assert.Contains("https://app.geocontext.ru/", html);
        Assert.Contains("https://github.com/softqwak/geocontext", html);
        Assert.Contains("https://github.com/softqwak/geocontext-distribution", html);
        Assert.Contains("https://github.com/softqwak/geocontext/tree/main/docs", html);
        Assert.Contains("0.3.0-alpha.1", html);
        Assert.Contains("VIEWER-ASSERTION/2", html);
        Assert.Contains("P-256", html);
        Assert.Contains("MIT", html);
        Assert.Contains("В разработке", html);
        Assert.Contains("В планах", html);
        Assert.Contains("https://app.geocontext.ru/auth/callback", html);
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
