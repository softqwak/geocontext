using System.Net;

namespace GeoContext;

/// <summary>Публичная витрина узла: кратко объясняет продукт и ведёт к сайтам проекта без входа и рабочих разделов.</summary>
internal static class PublicPage
{
    /// <summary>Формирует самостоятельную HTML-страницу витрины с идентификатором узла.</summary>
    /// <param name="did">Постоянный идентификатор сервиса.</param>
    /// <returns>Разметка страницы без сценариев и внешних ресурсов.</returns>
    internal static string Html(string did) => $$"""
        <!doctype html>
        <html lang="ru">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>Геоконтекст — карта, документы и проверяемый вывод</title>
        <meta name="description" content="Геоконтекст — открытый проект: карта, цитаты из документов и проверяемый вывод об объекте.">
        <meta name="theme-color" content="#f6f8fa" media="(prefers-color-scheme: light)">
        <meta name="theme-color" content="#0d1117" media="(prefers-color-scheme: dark)">
        <meta name="color-scheme" content="light dark">
        <link rel="canonical" href="https://geocontext.ru/">
        <link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 32 32'%3E%3Ccircle cx='16' cy='16' r='16' fill='%231f2328'/%3E%3Cg fill='none' stroke='%23ffffff' stroke-width='2' stroke-linecap='round' stroke-linejoin='round'%3E%3Cpath d='M16 7.5 7.5 11.5 16 15.5 24.5 11.5Z'/%3E%3Cpath d='M7.5 16 16 20 24.5 16'/%3E%3Cpath d='M7.5 20.5 16 24.5 24.5 20.5'/%3E%3C/g%3E%3C/svg%3E">
        <meta property="og:type" content="website">
        <meta property="og:site_name" content="Геоконтекст">
        <meta property="og:locale" content="ru_RU">
        <meta property="og:title" content="Геоконтекст — карта, документы и проверяемый вывод">
        <meta property="og:description" content="Карта, документы с цитатами и проверяемый вывод — в одном исследовании.">
        <meta property="og:url" content="https://geocontext.ru/">
        <style>
        @property --bg { syntax: '<color>'; inherits: true; initial-value: #f6f8fa; }
        @property --surface { syntax: '<color>'; inherits: true; initial-value: #eaeef2; }
        @property --card { syntax: '<color>'; inherits: true; initial-value: #ffffff; }
        @property --card-2 { syntax: '<color>'; inherits: true; initial-value: #f6f8fa; }
        @property --ink { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --ink-soft { syntax: '<color>'; inherits: true; initial-value: #32383f; }
        @property --muted { syntax: '<color>'; inherits: true; initial-value: #59636e; }
        @property --line { syntax: '<color>'; inherits: true; initial-value: #d0d7de; }
        @property --line-soft { syntax: '<color>'; inherits: true; initial-value: #d8dee4; }
        @property --line-strong { syntax: '<color>'; inherits: true; initial-value: #afb8c1; }
        @property --brand { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --brand-ink { syntax: '<color>'; inherits: true; initial-value: #ffffff; }
        @property --brand-2 { syntax: '<color>'; inherits: true; initial-value: #32383f; }
        @property --brand-soft { syntax: '<color>'; inherits: true; initial-value: rgba(31, 35, 40, .06); }
        @property --accent { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --accent-soft { syntax: '<color>'; inherits: true; initial-value: rgba(31, 35, 40, .08); }
        @property --accent-ink { syntax: '<color>'; inherits: true; initial-value: #ffffff; }
        @property --focus { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --grad-1 { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --grad-2 { syntax: '<color>'; inherits: true; initial-value: #6e7781; }
        @property --grad-3 { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --hero-ink { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --hero-muted { syntax: '<color>'; inherits: true; initial-value: #59636e; }
        @property --hero-line { syntax: '<color>'; inherits: true; initial-value: rgba(31, 35, 40, .12); }
        @property --header-glass { syntax: '<color>'; inherits: true; initial-value: rgba(255, 255, 255, .84); }
        @property --map-bg { syntax: '<color>'; inherits: true; initial-value: #ffffff; }
        @property --map-grid { syntax: '<color>'; inherits: true; initial-value: #d0d7de; }
        @property --mark-bg { syntax: '<color>'; inherits: true; initial-value: rgba(31, 35, 40, .14); }
        @property --parcel { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --zone-color { syntax: '<color>'; inherits: true; initial-value: #59636e; }
        @property --hit-color { syntax: '<color>'; inherits: true; initial-value: #1f2328; }
        @property --road { syntax: '<color>'; inherits: true; initial-value: #59636e; }
        @property --orb-1 { syntax: '<color>'; inherits: true; initial-value: rgba(140, 149, 159, .22); }
        @property --orb-2 { syntax: '<color>'; inherits: true; initial-value: rgba(110, 118, 129, .14); }
        @property --sheen { syntax: '<color>'; inherits: true; initial-value: rgba(255, 255, 255, .45); }
        @property --scan { syntax: '<color>'; inherits: true; initial-value: rgba(31, 35, 40, .07); }
        :root, :root:has(#theme-light:checked) {
          color-scheme: light;
          --bg: #f6f8fa;
          --surface: #eaeef2;
          --card: #ffffff;
          --card-2: #f6f8fa;
          --ink: #1f2328;
          --ink-soft: #32383f;
          --muted: #59636e;
          --line: #d0d7de;
          --line-soft: #d8dee4;
          --line-strong: #afb8c1;
          --brand: #1f2328;
          --brand-ink: #ffffff;
          --brand-2: #32383f;
          --brand-soft: rgba(31, 35, 40, .06);
          --accent: #1f2328;
          --accent-soft: rgba(31, 35, 40, .08);
          --accent-ink: #ffffff;
          --focus: #1f2328;
          --grad-1: #1f2328;
          --grad-2: #6e7781;
          --grad-3: #1f2328;
          --grad-text: linear-gradient(100deg, var(--grad-1) 0%, var(--grad-2) 34%, var(--grad-3) 62%, var(--grad-1) 100%);
          --shadow-sm: 0 1px 0 rgba(31, 35, 40, .04);
          --shadow: 0 8px 24px rgba(140, 149, 159, .2);
          --shadow-lg: 0 18px 44px -22px rgba(31, 35, 40, .32);
          --hero-ink: #1f2328;
          --hero-muted: #59636e;
          --hero-line: rgba(31, 35, 40, .12);
          --header-glass: rgba(255, 255, 255, .84);
          --map-bg: #ffffff;
          --map-grid: #d0d7de;
          --mark-bg: rgba(31, 35, 40, .14);
          --parcel: #1f2328;
          --zone-color: #59636e;
          --hit-color: #1f2328;
          --road: #59636e;
          --orb-1: rgba(140, 149, 159, .22);
          --orb-2: rgba(110, 118, 129, .14);
          --sheen: rgba(255, 255, 255, .45);
          --scan: rgba(31, 35, 40, .07);
          --tint-1: #2563eb;
          --tint-2: #0f8a5f;
          --tint-3: #0891b2;
          --tint-4: #b45309;
          --tint-5: #0e7490;
          --tint-bg: #eaf4fb;
          --tint-surface: #f7fbfd;
          --tint-line: #bcd6e6;
          --tint-ink: #12263a;
          --selection-bg: rgba(37, 99, 235, .20);
          --display: "Inter", "Segoe UI Variable Display", "Segoe UI", system-ui, -apple-system, BlinkMacSystemFont, "Helvetica Neue", Arial, sans-serif;
          --sans: "Inter", "Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, BlinkMacSystemFont, "Helvetica Neue", Arial, sans-serif;
          --mono: ui-monospace, "Cascadia Code", "SF Mono", Consolas, "Liberation Mono", monospace;
          --wrap: 1180px;
        }
        @media (prefers-color-scheme: dark) {
          :root {
            color-scheme: dark;
            --bg: #0d1117;
            --surface: #161b22;
            --card: #161b22;
            --card-2: #0d1117;
            --ink: #e6edf3;
            --ink-soft: #c9d1d9;
            --muted: #8d96a0;
            --line: #30363d;
            --line-soft: #21262d;
            --line-strong: #484f58;
            --brand: #e6edf3;
            --brand-ink: #0d1117;
            --brand-2: #c9d1d9;
            --brand-soft: rgba(230, 237, 243, .08);
            --accent: #e6edf3;
            --accent-soft: rgba(230, 237, 243, .1);
            --accent-ink: #0d1117;
            --focus: #e6edf3;
            --grad-1: #f0f6fc;
            --grad-2: #6e7781;
            --grad-3: #f0f6fc;
            --grad-text: linear-gradient(100deg, var(--grad-1) 0%, var(--grad-2) 34%, var(--grad-3) 62%, var(--grad-1) 100%);
            --shadow-sm: 0 1px 0 rgba(1, 4, 9, .4);
            --shadow: 0 8px 24px rgba(1, 4, 9, .6);
            --shadow-lg: 0 18px 44px -22px rgba(0, 0, 0, .75);
            --hero-ink: #e6edf3;
            --hero-muted: #8d96a0;
            --hero-line: rgba(230, 237, 243, .14);
            --header-glass: rgba(13, 17, 23, .84);
            --map-bg: #0d1117;
            --map-grid: #21262d;
            --mark-bg: rgba(230, 237, 243, .22);
            --parcel: #e6edf3;
            --zone-color: #8d96a0;
            --hit-color: #e6edf3;
            --road: #8d96a0;
            --orb-1: rgba(110, 118, 129, .14);
            --orb-2: rgba(72, 79, 88, .16);
            --sheen: rgba(255, 255, 255, .28);
            --scan: rgba(230, 237, 243, .07);
            --tint-1: #7cb8ff;
            --tint-2: #6fd6a4;
            --tint-3: #67d3e8;
            --tint-4: #e0a458;
            --tint-5: #4fc3b0;
            --tint-bg: #132430;
            --tint-surface: #101d27;
            --tint-line: #2f5166;
            --tint-ink: #e4f0f7;
            --selection-bg: rgba(124, 184, 255, .28);
          }
        }
        :root:has(#theme-dark:checked) {
          color-scheme: dark;
          --bg: #0d1117;
          --surface: #161b22;
          --card: #161b22;
          --card-2: #0d1117;
          --ink: #e6edf3;
          --ink-soft: #c9d1d9;
          --muted: #8d96a0;
          --line: #30363d;
          --line-soft: #21262d;
          --line-strong: #484f58;
          --brand: #e6edf3;
          --brand-ink: #0d1117;
          --brand-2: #c9d1d9;
          --brand-soft: rgba(230, 237, 243, .08);
          --accent: #e6edf3;
          --accent-soft: rgba(230, 237, 243, .1);
          --accent-ink: #0d1117;
          --focus: #e6edf3;
          --grad-1: #f0f6fc;
          --grad-2: #6e7781;
          --grad-3: #f0f6fc;
          --grad-text: linear-gradient(100deg, var(--grad-1) 0%, var(--grad-2) 34%, var(--grad-3) 62%, var(--grad-1) 100%);
          --shadow-sm: 0 1px 0 rgba(1, 4, 9, .4);
          --shadow: 0 8px 24px rgba(1, 4, 9, .6);
          --shadow-lg: 0 18px 44px -22px rgba(0, 0, 0, .75);
          --hero-ink: #e6edf3;
          --hero-muted: #8d96a0;
          --hero-line: rgba(230, 237, 243, .14);
          --header-glass: rgba(13, 17, 23, .84);
          --map-bg: #0d1117;
          --map-grid: #21262d;
          --mark-bg: rgba(230, 237, 243, .22);
          --parcel: #e6edf3;
          --zone-color: #8d96a0;
          --hit-color: #e6edf3;
          --road: #8d96a0;
          --orb-1: rgba(110, 118, 129, .14);
          --orb-2: rgba(72, 79, 88, .16);
          --sheen: rgba(255, 255, 255, .28);
          --scan: rgba(230, 237, 243, .07);
          --tint-1: #7cb8ff;
          --tint-2: #6fd6a4;
          --tint-3: #67d3e8;
          --tint-4: #e0a458;
          --tint-5: #4fc3b0;
          --tint-bg: #132430;
          --tint-surface: #101d27;
          --tint-line: #2f5166;
          --tint-ink: #e4f0f7;
          --selection-bg: rgba(124, 184, 255, .28);
        }
        /* Hold the cabinet button to gradually bring the palette back; release to enter the cabinet */
        :root:has(.btn-cabinet:active),
        :root:has(#theme-auto:checked):has(.btn-cabinet:active),
        :root:has(#theme-light:checked):has(.btn-cabinet:active),
        :root:has(#theme-dark:checked):has(.btn-cabinet:active) {
          transition:
            --bg 1.1s cubic-bezier(.22, 1, .36, 1), --surface 1.1s cubic-bezier(.22, 1, .36, 1),
            --card 1.15s cubic-bezier(.22, 1, .36, 1), --card-2 1.15s cubic-bezier(.22, 1, .36, 1),
            --line 1.2s cubic-bezier(.22, 1, .36, 1), --line-soft 1.2s cubic-bezier(.22, 1, .36, 1),
            --line-strong 1.25s cubic-bezier(.22, 1, .36, 1),
            --muted 1.35s cubic-bezier(.22, 1, .36, 1), --ink-soft 1.45s cubic-bezier(.22, 1, .36, 1),
            --ink 1.55s cubic-bezier(.22, 1, .36, 1),
            --hero-muted 1.35s cubic-bezier(.22, 1, .36, 1), --hero-ink 1.55s cubic-bezier(.22, 1, .36, 1),
            --hero-line 1.3s cubic-bezier(.22, 1, .36, 1),
            --header-glass 1.1s cubic-bezier(.22, 1, .36, 1), --map-bg 1.2s cubic-bezier(.22, 1, .36, 1),
            --map-grid 1.25s cubic-bezier(.22, 1, .36, 1), --mark-bg 1.4s cubic-bezier(.22, 1, .36, 1),
            --brand-soft 1.4s cubic-bezier(.22, 1, .36, 1), --brand 1.7s cubic-bezier(.22, 1, .36, 1),
            --brand-ink 1.7s cubic-bezier(.22, 1, .36, 1), --brand-2 1.75s cubic-bezier(.22, 1, .36, 1),
            --accent 1.7s cubic-bezier(.22, 1, .36, 1), --accent-soft 1.7s cubic-bezier(.22, 1, .36, 1),
            --accent-ink 1.7s cubic-bezier(.22, 1, .36, 1), --focus 1.7s cubic-bezier(.22, 1, .36, 1),
            --grad-1 1.85s cubic-bezier(.22, 1, .36, 1), --grad-2 1.9s cubic-bezier(.22, 1, .36, 1),
            --grad-3 1.95s cubic-bezier(.22, 1, .36, 1),
            --orb-1 1.6s cubic-bezier(.22, 1, .36, 1), --orb-2 1.65s cubic-bezier(.22, 1, .36, 1),
            --sheen 1.5s cubic-bezier(.22, 1, .36, 1), --scan 1.5s cubic-bezier(.22, 1, .36, 1),
            --road 1.8s cubic-bezier(.22, 1, .36, 1), --parcel 1.9s cubic-bezier(.22, 1, .36, 1),
            --zone-color 2s cubic-bezier(.22, 1, .36, 1), --hit-color 2.1s cubic-bezier(.22, 1, .36, 1);
        }
        :root:has(.btn-cabinet:active),
        :root:has(#theme-auto:checked):has(.btn-cabinet:active),
        :root:has(#theme-light:checked):has(.btn-cabinet:active) {
          --bg: #f2f8f9;
          --surface: #e4f1f2;
          --card: #fdfefe;
          --card-2: #f3f9fa;
          --ink: #12263a;
          --ink-soft: #2a4a61;
          --muted: #587386;
          --line: #c9dde7;
          --line-soft: #deebf1;
          --line-strong: #9dbdcf;
          --brand: #2563eb;
          --brand-ink: #ffffff;
          --brand-2: #0f8a5f;
          --brand-soft: rgba(37, 99, 235, .10);
          --accent: #0f8a5f;
          --accent-soft: rgba(15, 138, 95, .10);
          --accent-ink: #ffffff;
          --focus: #2563eb;
          --grad-1: #2563eb;
          --grad-2: #0d9488;
          --grad-3: #16a34a;
          --hero-ink: #12263a;
          --hero-muted: #42657e;
          --hero-line: rgba(37, 99, 235, .20);
          --header-glass: rgba(252, 254, 255, .86);
          --map-bg: #f8fcfd;
          --map-grid: #d5e6ee;
          --mark-bg: rgba(22, 163, 74, .16);
          --parcel: #2563eb;
          --zone-color: #0f8a5f;
          --hit-color: #b45309;
          --road: #0891b2;
          --orb-1: rgba(37, 99, 235, .20);
          --orb-2: rgba(16, 185, 129, .16);
          --sheen: rgba(255, 255, 255, .5);
          --scan: rgba(37, 99, 235, .08);
        }
        :root:has(#theme-dark:checked):has(.btn-cabinet:active) {
          --bg: #0c1620;
          --surface: #122230;
          --card: #132533;
          --card-2: #0b141d;
          --ink: #e4eef5;
          --ink-soft: #c3d5e0;
          --muted: #8fa8b8;
          --line: #284257;
          --line-soft: #1b3041;
          --line-strong: #3d5f78;
          --brand: #6aa9ff;
          --brand-ink: #0c1620;
          --brand-2: #7fe0b4;
          --brand-soft: rgba(106, 169, 255, .14);
          --accent: #5fd0a0;
          --accent-soft: rgba(95, 208, 160, .14);
          --accent-ink: #0c1620;
          --focus: #8cc0ff;
          --grad-1: #8cc0ff;
          --grad-2: #7fe0b4;
          --grad-3: #67d3e8;
          --hero-ink: #e4eef5;
          --hero-muted: #9db7c8;
          --hero-line: rgba(157, 183, 200, .28);
          --header-glass: rgba(12, 22, 32, .84);
          --map-bg: #0c1620;
          --map-grid: #1d3142;
          --mark-bg: rgba(127, 224, 180, .22);
          --parcel: #6aa9ff;
          --zone-color: #5fd0a0;
          --hit-color: #e0a458;
          --road: #67d3e8;
          --orb-1: rgba(76, 141, 255, .22);
          --orb-2: rgba(64, 200, 150, .14);
          --sheen: rgba(255, 255, 255, .26);
          --scan: rgba(140, 192, 255, .10);
        }
        @media (prefers-color-scheme: dark) {
          :root:has(.btn-cabinet:active),
          :root:has(#theme-auto:checked):has(.btn-cabinet:active) {
            --bg: #0c1620;
            --surface: #122230;
            --card: #132533;
            --card-2: #0b141d;
            --ink: #e4eef5;
            --ink-soft: #c3d5e0;
            --muted: #8fa8b8;
            --line: #284257;
            --line-soft: #1b3041;
            --line-strong: #3d5f78;
            --brand: #6aa9ff;
            --brand-ink: #0c1620;
            --brand-2: #7fe0b4;
            --brand-soft: rgba(106, 169, 255, .14);
            --accent: #5fd0a0;
            --accent-soft: rgba(95, 208, 160, .14);
            --accent-ink: #0c1620;
            --focus: #8cc0ff;
            --grad-1: #8cc0ff;
            --grad-2: #7fe0b4;
            --grad-3: #67d3e8;
            --hero-ink: #e4eef5;
            --hero-muted: #9db7c8;
            --hero-line: rgba(157, 183, 200, .28);
            --header-glass: rgba(12, 22, 32, .84);
            --map-bg: #0c1620;
            --map-grid: #1d3142;
            --mark-bg: rgba(127, 224, 180, .22);
            --parcel: #6aa9ff;
            --zone-color: #5fd0a0;
            --hit-color: #e0a458;
            --road: #67d3e8;
            --orb-1: rgba(76, 141, 255, .22);
            --orb-2: rgba(64, 200, 150, .14);
            --sheen: rgba(255, 255, 255, .26);
            --scan: rgba(140, 192, 255, .10);
          }
        }
        .btn.btn-cabinet:active { transform: translateY(1px) scale(.985); }
        .btn.btn-cabinet:active .arrow { transform: translate(2px, -2px); }
        .theme-radio { position: absolute; width: 1px; height: 1px; margin: -1px; opacity: 0; pointer-events: none; }
        *, *::before, *::after { box-sizing: border-box; }
        html { scroll-behavior: smooth; scroll-padding-top: 100px; -webkit-text-size-adjust: 100%; }
        body {
          margin: 0;
          background: var(--bg);
          color: var(--ink);
          font: 16px/1.6 var(--sans);
          -webkit-font-smoothing: antialiased;
          text-rendering: optimizeLegibility;
          overflow-x: clip;
        }
        h1, h2, h3, p, figure, ul { margin: 0; }
        h1, h2, h3 { font-family: var(--display); font-weight: 700; line-height: 1.06; letter-spacing: -.036em; text-wrap: balance; }
        a { color: inherit; }
        svg { flex: none; }
        ::selection { background: var(--selection-bg); color: inherit; }
        :focus-visible { outline: 2px solid var(--focus); outline-offset: 3px; border-radius: 8px; }
        .wrap { width: min(100% - 40px, var(--wrap)); margin-inline: auto; }
        .skip-link {
          position: fixed; top: -100px; left: 16px; z-index: 100;
          padding: 10px 16px; border-radius: 8px;
          background: var(--ink); color: var(--bg);
          font-weight: 600; text-decoration: none;
        }
        .skip-link:focus { top: 14px; }

        /* Floating header */
        .site-header { position: sticky; top: 12px; z-index: 60; margin-top: 12px; --focus: var(--ink); }
        .header-inner {
          display: flex; align-items: center; gap: 18px; min-height: 58px; padding: 7px 8px 7px 16px;
          color: var(--ink);
          background: var(--header-glass);
          border: 1px solid var(--line);
          border-radius: 14px;
          -webkit-backdrop-filter: blur(18px) saturate(1.2); backdrop-filter: blur(18px) saturate(1.2);
          box-shadow: var(--shadow-sm), 0 16px 36px -26px rgba(0, 0, 0, .45);
        }
        .brand { display: inline-flex; align-items: center; gap: 10px; text-decoration: none; flex: none; color: var(--ink); }
        .brand-mark {
          display: grid; place-items: center; width: 32px; height: 32px; flex: none;
          border-radius: 50%; background: var(--brand); color: var(--brand-ink);
        }
        .brand-mark svg { width: 18px; height: 18px; display: block; }
        .brand-text { display: grid; line-height: 1.1; font-weight: 650; font-size: 15.5px; letter-spacing: -.01em; }
        .brand-text small { margin-top: 4px; color: var(--muted); font-size: 9.5px; font-weight: 600; letter-spacing: .18em; text-transform: uppercase; }
        .header-actions { display: flex; align-items: center; gap: 8px; flex: none; margin-left: auto; }
        .theme-switch {
          display: inline-flex; align-items: center; gap: 2px; padding: 3px; border-radius: 9px;
          background: var(--surface); border: 1px solid var(--line);
        }
        .theme-switch label {
          display: grid; place-items: center; width: 28px; height: 28px; border-radius: 6px;
          color: var(--muted); cursor: pointer;
          transition: color .2s ease, background .2s ease;
        }
        .theme-switch label:hover { color: var(--ink); background: var(--brand-soft); }
        .theme-switch label svg { width: 14px; height: 14px; }
        :root:has(#theme-auto:checked) label[for="theme-auto"],
        :root:has(#theme-light:checked) label[for="theme-light"],
        :root:has(#theme-dark:checked) label[for="theme-dark"] {
          background: var(--ink); color: var(--bg); box-shadow: 0 2px 6px -2px rgba(0, 0, 0, .35);
        }
        :root:has(#theme-auto:focus-visible) label[for="theme-auto"],
        :root:has(#theme-light:focus-visible) label[for="theme-light"],
        :root:has(#theme-dark:focus-visible) label[for="theme-dark"] {
          outline: 2px solid var(--focus); outline-offset: 2px;
        }
        .header-link {
          display: inline-flex; align-items: center; gap: 7px; padding: 8px 11px; border-radius: 8px;
          color: var(--muted); font-size: 13.5px; font-weight: 550; text-decoration: none;
          transition: color .2s, background .2s, border-color .2s;
        }
        .header-link:hover { color: var(--ink); background: var(--brand-soft); }
        .header-link svg { width: 16px; height: 16px; }
        .header-docs { color: var(--ink); border: 1px solid var(--line-strong); background: var(--card); }
        .header-docs:hover { color: var(--ink); background: var(--surface); border-color: var(--ink); }
        .btn {
          position: relative; display: inline-flex; align-items: center; justify-content: center; gap: 9px;
          min-height: 48px; padding: 0 20px; border-radius: 10px;
          font-size: 14.5px; font-weight: 600; line-height: 1.2; letter-spacing: -.005em;
          text-align: center; text-decoration: none; white-space: nowrap;
          transition: transform .2s ease, background .2s ease, border-color .2s ease, box-shadow .2s ease, color .2s ease;
        }
        .btn-primary { overflow: hidden; isolation: isolate; }
        .btn-primary::after {
          content: ""; position: absolute; inset: -40% auto -40% -70%; z-index: -1; width: 46%;
          background: linear-gradient(100deg, transparent, var(--sheen), transparent);
          transform: skewX(-18deg); animation: sheen 5.5s ease-in-out infinite;
        }
        .btn svg { width: 16px; height: 16px; transition: transform .2s ease; }
        .btn-primary {
          color: var(--brand-ink);
          background: var(--brand);
          box-shadow: 0 12px 26px -16px rgba(0, 0, 0, .55), inset 0 1px 0 rgba(255, 255, 255, .12);
        }
        .btn-primary:hover { transform: translateY(-2px); box-shadow: 0 18px 32px -16px rgba(0, 0, 0, .55); }
        .btn-primary:hover .arrow { transform: translate(2px, -2px); }
        .btn-ghost { color: var(--ink); border: 1px solid var(--line); background: transparent; }
        .btn-ghost:hover { background: var(--brand-soft); border-color: var(--line-strong); transform: translateY(-2px); }
        .btn-ghost:hover .arrow { transform: translate(2px, -2px); }
        .btn-quick { color: var(--ink); border: 1px solid var(--line-strong); background: var(--card); box-shadow: var(--shadow-sm); }
        .btn-quick:hover { background: var(--surface); border-color: var(--ink); transform: translateY(-2px); box-shadow: var(--shadow); }
        .btn-quick:hover .arrow { transform: translate(2px, -2px); }
        .btn-sm { min-height: 38px; padding: 0 14px; font-size: 13px; border-radius: 8px; }
        .scroll-progress {
          position: fixed; inset: 0 0 auto 0; z-index: 90; height: 2px; pointer-events: none;
          background: linear-gradient(90deg, var(--ink) 0%, var(--muted) 55%, var(--ink) 100%);
          transform-origin: 0 50%; transform: scaleX(0);
        }
        @supports (animation-timeline: scroll()) {
          @media (prefers-reduced-motion: no-preference) {
            .scroll-progress { animation: progress linear both; animation-timeline: scroll(root); }
          }
        }


        /* Hero */
        .hero {
          position: relative; isolation: isolate; overflow: hidden; overflow: clip; margin-top: -70px;
          padding: 144px 0 124px; color: var(--hero-ink);
          background:
            radial-gradient(880px 520px at 86% 4%, var(--orb-1), transparent 62%),
            radial-gradient(760px 580px at 0% 100%, var(--orb-2), transparent 68%),
            var(--bg);
          --focus: var(--ink);
        }
        .hero-bg { position: absolute; inset: 0; z-index: -2; pointer-events: none; }
        .hero-bg::after {
          content: ""; position: absolute; inset: 0; opacity: 0; pointer-events: none;
          background:
            radial-gradient(58% 55% at 16% 20%, color-mix(in srgb, var(--tint-1) 24%, transparent), transparent 70%),
            radial-gradient(52% 55% at 84% 74%, color-mix(in srgb, var(--tint-2) 22%, transparent), transparent 70%);
        }
        /* Background reacts stronger to hover and press */
        .hero::before, .what::after, .site-footer::after {
          content: ""; position: absolute; inset: 0; z-index: -1; pointer-events: none; opacity: 0;
          transition: opacity 1.5s ease;
        }
        .hero::before {
          background:
            radial-gradient(62% 58% at 14% 18%, color-mix(in srgb, var(--tint-1) 42%, transparent), transparent 72%),
            radial-gradient(56% 58% at 86% 76%, color-mix(in srgb, var(--tint-2) 38%, transparent), transparent 72%);
        }
        .what::after {
          background:
            radial-gradient(58% 72% at 12% 16%, color-mix(in srgb, var(--tint-1) 36%, transparent), transparent 72%),
            radial-gradient(54% 68% at 88% 84%, color-mix(in srgb, var(--tint-2) 36%, transparent), transparent 72%);
        }
        .site-footer::after {
          background:
            radial-gradient(52% 82% at 10% 28%, color-mix(in srgb, var(--tint-1) 32%, transparent), transparent 72%),
            radial-gradient(48% 78% at 90% 74%, color-mix(in srgb, var(--tint-2) 30%, transparent), transparent 72%);
        }
        .hero:hover::before, .what:hover::after, .site-footer:hover::after { opacity: .72; transition-duration: 1.2s; transition-delay: .2s; }
        .hero:active::before, .what:active::after, .site-footer:active::after { opacity: 1; transition-duration: .7s; transition-delay: .1s; }
        .hero-bg::before {
          content: ""; position: absolute; inset: 0;
          background-image:
            linear-gradient(var(--line) 1px, transparent 1px),
            linear-gradient(90deg, var(--line) 1px, transparent 1px);
          background-size: 64px 64px; opacity: .55;
          -webkit-mask-image: radial-gradient(ellipse 85% 72% at 50% 36%, #000 18%, transparent 76%);
          mask-image: radial-gradient(ellipse 85% 72% at 50% 36%, #000 18%, transparent 76%);
        }
        .orb { position: absolute; border-radius: 50%; filter: blur(90px); opacity: .8; }
        .orb-1 { width: 500px; height: 500px; right: -120px; top: -170px; background: radial-gradient(circle, var(--orb-1), transparent 65%); animation: drift 18s ease-in-out infinite alternate; }
        .orb-2 { width: 560px; height: 560px; left: -190px; bottom: -260px; background: radial-gradient(circle, var(--orb-2), transparent 65%); animation: drift 22s ease-in-out infinite alternate-reverse; }
        .hero-contours { position: absolute; inset: 0; z-index: -1; width: 100%; height: 100%; pointer-events: none; opacity: .85; }
        .hero-contours > g:nth-child(1) { color: var(--line-strong); }
        .hero-contours > g:nth-child(2) { color: var(--ink); }
        .hero-contours > g:nth-child(3) { color: var(--muted); }
        .hero-contours > g:first-child path { stroke: currentColor; stroke-dasharray: 26 18; animation: contourMove 30s linear infinite; }
        .hero-contours > g:first-child path:nth-child(2n) { animation-duration: 42s; animation-direction: reverse; }
        .hero-contours > g:nth-child(2) ellipse { stroke: currentColor; transform-box: fill-box; transform-origin: center; animation: ripple 9s ease-in-out infinite; }
        .hero-contours > g:nth-child(2) ellipse:nth-child(2) { animation-delay: 1.2s; }
        .hero-contours > g:nth-child(2) ellipse:nth-child(3) { animation-delay: 2.4s; }
        .hero-contours > g:nth-child(3) circle { fill: currentColor; }
        .hero-grid { display: grid; grid-template-columns: minmax(0, .86fr) minmax(0, 1.14fr); gap: 52px; align-items: center; }
        .hero-pill {
          display: inline-flex; align-items: center; gap: 9px; padding: 7px 13px 7px 11px;
          border: 1px solid var(--line); border-radius: 8px; background: var(--card);
          color: var(--muted); font-size: 11px; font-weight: 650; letter-spacing: .1em; text-transform: uppercase;
          box-shadow: var(--shadow-sm);
        }
        .hero-pill .dot { width: 7px; height: 7px; border-radius: 2px; background: var(--ink); box-shadow: 0 0 0 3px var(--brand-soft); animation: pulse 2.8s ease-in-out infinite; }
        .hero h1 { margin-top: 24px; font-size: clamp(2.75rem, 5.2vw, 4.9rem); font-weight: 700; line-height: 1; letter-spacing: -.045em; color: var(--hero-ink); }
        .hero h1 em {
          font-style: normal; color: var(--hero-ink);
          background: var(--grad-text);
          background-size: 220% 100%;
          -webkit-background-clip: text; background-clip: text;
          -webkit-text-fill-color: transparent;
          animation: shimmerText 7s ease-in-out infinite alternate;
        }
        .hero-lead { margin-top: 24px; max-width: 520px; color: var(--hero-muted); font-size: clamp(1.02rem, 1.25vw, 1.14rem); line-height: 1.6; }
        .hero-actions { display: flex; flex-wrap: wrap; gap: 10px; margin-top: 30px; }
        .hero-note { display: inline-flex; align-items: center; gap: 8px; margin-top: 20px; color: var(--muted); font-size: 12.5px; }
        .hero-note svg { width: 16px; height: 16px; color: var(--ink); }

        .hero-visual { position: relative; min-width: 0; }
        .hero-visual::before { content: ""; position: absolute; inset: 10% -8% -12% -8%; z-index: -1; border-radius: 36px; background: var(--brand-soft); filter: blur(44px); opacity: .9; }
        .map-card {
          position: relative; padding: 12px; border-radius: 16px;
          background: var(--card);
          border: 1px solid var(--line);
          box-shadow: var(--shadow-lg), var(--shadow-sm);
        }
        .map-top { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 3px 5px 11px; color: var(--muted); font-size: 12px; }
        .map-top strong { color: var(--ink); font-weight: 600; }
        .map-window { display: inline-flex; align-items: center; gap: 9px; white-space: nowrap; }
        .map-dots { display: inline-flex; gap: 5px; }
        .map-dots i { width: 7px; height: 7px; border-radius: 2px; background: var(--line-strong); }
        .map-dots i:first-child { background: var(--ink); }
        .map-tabs { display: inline-flex; gap: 2px; padding: 3px; border-radius: 8px; background: var(--surface); border: 1px solid var(--line); font-size: 11px; font-weight: 600; color: var(--muted); }
        .map-tabs label { padding: 5px 11px; border-radius: 6px; white-space: nowrap; cursor: pointer; transition: background .25s ease, color .25s ease; }
        .map-tabs label:hover { color: var(--ink); background: var(--brand-soft); }
        .tab-radio { position: absolute; width: 1px; height: 1px; opacity: 0; pointer-events: none; }
        #demo-map:checked ~ .map-top label[for="demo-map"],
        #demo-docs:checked ~ .map-top label[for="demo-docs"],
        #demo-report:checked ~ .map-top label[for="demo-report"] { background: var(--ink); color: var(--bg); }
        #demo-map:focus-visible ~ .map-top label[for="demo-map"],
        #demo-docs:focus-visible ~ .map-top label[for="demo-docs"],
        #demo-report:focus-visible ~ .map-top label[for="demo-report"] { outline: 2px solid var(--focus); outline-offset: 2px; }
        .map-body { display: grid; }
        .demo-panel {
          grid-area: 1 / 1; min-width: 0; position: relative;
          opacity: 0; visibility: hidden; transform: translateY(12px) scale(.985);
          transition: opacity .4s ease, transform .5s cubic-bezier(.2, .7, .2, 1), visibility .4s;
        }
        #demo-map:checked ~ .map-body .panel-map,
        #demo-docs:checked ~ .map-body .panel-docs,
        #demo-report:checked ~ .map-body .panel-report { opacity: 1; visibility: visible; transform: none; }
        .map-canvas { position: relative; aspect-ratio: 640 / 508; overflow: hidden; border-radius: 10px; border: 1px solid var(--line); background: var(--map-bg); }
        .map-canvas > svg { display: block; width: 100%; height: 100%; }
        .map-canvas::after {
          content: ""; position: absolute; inset: 0; pointer-events: none;
          background: linear-gradient(105deg, transparent 42%, var(--scan) 50%, transparent 58%);
          transform: translateX(-100%); animation: scan 7s ease-in-out infinite;
        }
        .map-terrain { fill: var(--map-bg); }
        .map-grid-line { stroke: var(--map-grid); }
        .map-contours { stroke: var(--muted); opacity: .22; }
        .map-buildings { fill: var(--muted); fill-opacity: .07; stroke: var(--line-strong); stroke-opacity: .65; }
        .map-road-casing { fill: none; stroke: var(--road); stroke-linecap: round; stroke-opacity: .45; }
        .map-road { fill: none; stroke: var(--road); stroke-linecap: round; stroke-opacity: .8; }
        .map-river-bank { fill: none; stroke: var(--road); stroke-linecap: round; stroke-opacity: .4; }
        .map-river-line { fill: none; stroke: var(--road); stroke-linecap: round; stroke-opacity: .75; }
        .map-zone { fill: var(--zone-color); fill-opacity: .08; }
        .map-parcel { fill: var(--parcel); fill-opacity: .03; stroke: var(--parcel); stroke-width: 2.4; stroke-linejoin: round; }
        .map-hit { fill: var(--hit-color); fill-opacity: .18; }
        .map-hit-hatch { fill: url(#hatch); }
        .map-hatch-line { stroke: var(--hit-color); stroke-opacity: .55; }
        .zone-flow { fill: none; stroke: var(--zone-color); stroke-opacity: .8; stroke-width: 1.8; stroke-dasharray: 7 6; stroke-linejoin: round; animation: dashMove 1.6s linear infinite; }
        .map-vertices circle { fill: var(--map-bg); stroke: var(--ink); stroke-width: 2; }
        .map-ping { fill: var(--ink); opacity: .2; transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; }
        .map-ping-2 { fill: none; stroke: var(--ink); stroke-width: 1.4; opacity: .55; transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; animation-delay: 1.1s; }
        .map-ping-3 { fill: none; stroke: var(--muted); stroke-width: 1.3; opacity: .5; transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; animation-delay: 2.2s; }
        .map-hit-core { fill: var(--ink); fill-opacity: .12; stroke: var(--ink); stroke-opacity: .5; stroke-width: 1.2; }
        .map-hit-dot { fill: var(--ink); stroke: var(--map-bg); stroke-width: 2.2; }
        .map-scale { fill: none; stroke: var(--muted); stroke-linecap: round; }
        .map-scale text { fill: var(--muted); stroke: none; }
        .map-compass-disc { fill: var(--card); stroke: var(--line-strong); }
        .map-compass-needle { fill: var(--ink); }
        .map-compass-label { fill: var(--muted); }
        .map-label {
          position: absolute; display: inline-flex; align-items: center; gap: 7px;
          padding: 6px 10px; border-radius: 8px; white-space: nowrap;
          background: var(--header-glass); border: 1px solid var(--line);
          color: var(--ink); font-size: 11px; font-weight: 600; line-height: 1.2; letter-spacing: .01em;
          box-shadow: var(--shadow-sm), 0 8px 20px -12px rgba(0, 0, 0, .35);
          -webkit-backdrop-filter: blur(10px); backdrop-filter: blur(10px);
        }
        .map-label i { width: 7px; height: 7px; border-radius: 2px; flex: none; }
        .map-label.parcel { top: 10.5%; left: 6%; }
        .map-label.parcel i { background: var(--parcel); }
        .map-label.zone { top: 11%; right: 5%; }
        .map-label.zone i { background: var(--zone-color); }
        .map-label.hit { top: 37%; left: 57.5%; }
        .map-label.hit i { background: var(--hit-color); box-shadow: 0 0 0 3px var(--brand-soft); }
        .map-foot { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px 14px; padding: 12px 5px 2px; color: var(--muted); font-size: 11.5px; }
        .legend { display: flex; flex-wrap: wrap; gap: 7px 14px; }
        .legend span { display: inline-flex; align-items: center; gap: 6px; white-space: nowrap; }
        .legend i { width: 9px; height: 9px; border-radius: 2px; flex: none; }
        .sw-parcel { background: var(--parcel); }
        .sw-zone { background: var(--zone-color); }
        .sw-hit { background: var(--hit-color); }
        .map-coords { font-family: var(--mono); font-size: 10.5px; letter-spacing: .03em; color: var(--muted); white-space: nowrap; }
        .float-card {
          position: absolute; right: -18px; bottom: 52px; z-index: 3; width: 268px; padding: 16px 17px 15px;
          border-radius: 12px; background: var(--card); color: var(--ink); border: 1px solid var(--line-strong);
          box-shadow: var(--shadow-lg);
          transform: rotate(-1.2deg);
          animation: floaty 6.5s ease-in-out infinite;
        }
        .float-tag { display: inline-flex; align-items: center; gap: 6px; padding: 3px 8px; border-radius: 6px; background: var(--surface); border: 1px solid var(--line); color: var(--muted); font-size: 9.5px; font-weight: 700; letter-spacing: .1em; text-transform: uppercase; }
        .float-card p { margin: 10px 0 9px; font: 600 16px/1.36 var(--sans); letter-spacing: -.02em; }
        .float-card small { display: block; color: var(--muted); font-size: 11.5px; line-height: 1.45; }
        .float-card small b { color: var(--ink); font-weight: 600; }

        /* Demo panels: documents and report */
        .doc-panel, .rp-panel {
          display: flex; flex-direction: column; gap: 10px; padding: 14px; min-height: 100%;
          border-radius: 10px; border: 1px solid var(--line); color: var(--ink);
          background: var(--card-2);
        }
        .panel-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; color: var(--muted); font-size: 11.5px; padding: 1px 2px 2px; }
        .panel-head strong { color: var(--ink); font-weight: 600; }
        .mini-chip { display: inline-flex; align-items: center; gap: 5px; padding: 3px 8px; border-radius: 6px; background: var(--surface); border: 1px solid var(--line); color: var(--muted); font-size: 9.5px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; white-space: nowrap; }
        .doc-list { display: grid; gap: 8px; }
        .doc-row {
          display: grid; grid-template-columns: 34px minmax(0, 1fr) auto; gap: 11px; align-items: center;
          padding: 9px 12px; border-radius: 10px; background: var(--card); border: 1px solid var(--line);
          transition: background .25s ease, border-color .25s ease, transform .25s ease;
        }
        .doc-row:hover { border-color: var(--line-strong); transform: translateX(2px); }
        .doc-row.hit { border-color: var(--ink); box-shadow: inset 3px 0 0 var(--ink); }
        .doc-ext { display: grid; place-items: center; width: 34px; height: 34px; border-radius: 8px; background: var(--surface); border: 1px solid var(--line); color: var(--muted); font: 700 8.5px/1 var(--mono); letter-spacing: .04em; }
        .doc-row.hit .doc-ext { background: var(--ink); border-color: var(--ink); color: var(--card); }
        .doc-row div b { display: block; color: var(--ink); font-size: 12.5px; font-weight: 600; line-height: 1.3; }
        .doc-row div span { display: block; margin-top: 2px; color: var(--muted); font-size: 11px; line-height: 1.35; }
        .doc-ver { justify-self: end; color: var(--muted); font: 600 10px/1 var(--mono); white-space: nowrap; }
        .panel-foot { display: flex; align-items: center; justify-content: space-between; gap: 10px; margin-top: auto; padding: 2px 2px 0; color: var(--muted); font-size: 10.5px; }
        .panel-foot b { color: var(--ink); font-weight: 600; }
        .doc-quote { padding: 10px 12px; border-radius: 10px; background: var(--card); border: 1px dashed var(--line-strong); color: var(--ink-soft); font-size: 11.5px; line-height: 1.5; }
        .doc-quote b { display: block; margin-bottom: 4px; color: var(--muted); font: 700 9.5px/1 var(--sans); letter-spacing: .12em; text-transform: uppercase; }
        .doc-quote mark { background: var(--mark-bg); color: var(--ink); border-radius: 3px; padding: 0 3px; }
        .rp-facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
        .rp-fact { padding: 9px 10px; border-radius: 9px; background: var(--card); border: 1px solid var(--line); color: var(--ink); font-size: 11.5px; font-weight: 600; line-height: 1.25; }
        .rp-fact small { display: block; margin-bottom: 4px; color: var(--muted); font: 600 8.5px/1.2 var(--sans); letter-spacing: .1em; text-transform: uppercase; }
        .rp-q { color: var(--ink); font-size: clamp(13.5px, 1.45vw, 16px); font-weight: 650; line-height: 1.3; letter-spacing: -.015em; }
        .rp-answer { padding: 11px 13px; border-radius: 10px; background: var(--card); border: 1px solid var(--line); color: var(--ink-soft); font-size: 12px; line-height: 1.5; }
        .rp-answer em { display: block; margin-bottom: 4px; color: var(--muted); font: 700 9.5px/1 var(--sans); font-style: normal; letter-spacing: .12em; text-transform: uppercase; }
        .rp-cites { display: flex; flex-wrap: wrap; gap: 6px; }
        .rp-cite { display: inline-flex; align-items: center; gap: 6px; padding: 5px 10px 5px 6px; border-radius: 8px; background: var(--card); border: 1px solid var(--line); color: var(--ink-soft); font-size: 10.5px; font-weight: 600; white-space: nowrap; }
        .rp-cite b { display: grid; place-items: center; width: 17px; height: 17px; border-radius: 4px; background: var(--brand-soft); color: var(--ink); font: 700 9px/1 var(--mono); }

        /* Sections */
        .section { padding: 84px 0 92px; }
        .section-head { max-width: 780px; margin-bottom: 34px; }
        .section-head.center { margin-inline: auto; text-align: center; }
        .h2 { font-size: clamp(2rem, 3.8vw, 3.15rem); line-height: 1.06; letter-spacing: -.04em; }
        .h2 em {
          font-style: normal; color: var(--ink);
          background: var(--grad-text);
          background-size: 220% 100%;
          -webkit-background-clip: text; background-clip: text; -webkit-text-fill-color: transparent;
          animation: shimmerText 8s ease-in-out infinite alternate;
        }

        /* Animated visual explainers */
        .what { position: relative; isolation: isolate; background: var(--surface); border-top: 1px solid var(--line); border-bottom: 1px solid var(--line); }
        .what::before {
          content: ""; position: absolute; inset: 0; z-index: -1; opacity: 0; pointer-events: none;
          background:
            radial-gradient(55% 70% at 14% 18%, color-mix(in srgb, var(--tint-1) 16%, transparent), transparent 70%),
            radial-gradient(50% 65% at 86% 82%, color-mix(in srgb, var(--tint-2) 16%, transparent), transparent 70%);
        }
        .visual-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 16px; }
        .visual-card {
          display: flex; flex-direction: column; padding: 14px;
          border-radius: 14px; background: var(--card);
          border: 1px solid var(--line); box-shadow: var(--shadow-sm);
          transition: transform .25s ease, box-shadow .25s ease, border-color .25s ease;
        }
        .visual-card:hover { transform: translateY(-4px); box-shadow: var(--shadow); border-color: var(--line-strong); }
        .visual-stage {
          position: relative; aspect-ratio: 16 / 11; margin-bottom: 14px; border-radius: 10px; overflow: hidden;
          border: 1px solid var(--line);
          background: var(--card-2);
          box-shadow: inset 0 1px 0 rgba(255, 255, 255, .04);
        }
        .visual-stage > svg { display: block; width: 100%; height: 100%; }
        .visual-stage::after {
          content: ""; position: absolute; inset: 0; pointer-events: none;
          background: linear-gradient(105deg, transparent 44%, var(--scan) 50%, transparent 56%);
          transform: translateX(-100%); animation: scan 7s ease-in-out infinite;
        }
        .visual-card h3 { margin-bottom: 6px; padding-inline: 3px; font-size: 20px; font-weight: 650; letter-spacing: -.025em; }
        .visual-card p { padding: 0 3px 3px; color: var(--muted); font-size: 14px; line-height: 1.58; }
        .mini-grid-line { stroke: var(--line-strong); stroke-opacity: .55; }
        .mini-zone-area { fill: var(--zone-color); fill-opacity: .08; }
        .mini-parcel { fill: var(--parcel); fill-opacity: .03; stroke: var(--parcel); stroke-width: 2.2; stroke-linejoin: round; }
        .mini-hit { fill: var(--hit-color); fill-opacity: .18; }
        .mini-hatch-line { stroke: var(--hit-color); stroke-opacity: .55; }
        .mini-zone { stroke: var(--zone-color); stroke-opacity: .8; stroke-width: 1.8; stroke-linejoin: round; stroke-dasharray: 7 6; animation: dashMove 1.6s linear infinite; }
        .mini-ping { fill: var(--hit-color); opacity: .2; transform-origin: 212px 128px; animation: ping 3.2s ease-out infinite; }
        .mini-hit-ring { fill: var(--hit-color); fill-opacity: .12; stroke: var(--hit-color); stroke-opacity: .5; stroke-width: 1.2; }
        .mini-hit-dot { fill: var(--hit-color); stroke: var(--map-bg); stroke-width: 2.2; }
        .mini-doc { position: absolute; inset: 18px; display: flex; flex-direction: column; gap: 8px; padding: 13px; border-radius: 9px; background: var(--card); border: 1px solid var(--line); overflow: hidden; }
        .mini-doc-top { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding-bottom: 4px; }
        .mini-ext { padding: 4px 7px; border-radius: 5px; background: var(--ink); color: var(--card); font: 700 8px/1 var(--mono); letter-spacing: .04em; }
        .mini-ver { color: var(--muted); font: 600 9.5px/1 var(--mono); }
        .mini-line { height: 5px; border-radius: 2px; background: var(--line-strong); }
        .w90 { width: 90%; } .w80 { width: 80%; } .w75 { width: 75%; } .w70 { width: 70%; } .w60 { width: 60%; } .w48 { width: 48%; }
        .mini-line, .mini-answer-lines span { animation: linePulse 4.2s ease-in-out infinite; }
        .mini-doc .w75 { animation-delay: .2s; }
        .mini-doc .w90 { animation-delay: .4s; }
        .mini-quote { position: relative; display: grid; gap: 6px; margin-top: auto; padding: 10px 11px; border-radius: 8px; background: var(--card-2); border: 1px dashed var(--line-strong); overflow: hidden; }
        .mini-quote span { display: block; height: 5px; border-radius: 2px; background: var(--line-strong); }
        .mini-quote .hl { width: 86%; background: var(--ink); animation: quoteGlow 3.2s ease-in-out infinite; }
        .mini-scan { position: absolute; left: 0; right: 0; top: 0; height: 46px; pointer-events: none; background: linear-gradient(180deg, transparent, var(--scan), transparent); animation: docScan 4.2s ease-in-out infinite; }
        .mini-report { position: absolute; inset: 18px; display: flex; flex-direction: column; gap: 10px; }
        .mini-answer { display: flex; align-items: flex-start; gap: 11px; flex: 1; padding: 13px; border-radius: 9px; background: var(--card); border: 1px solid var(--line); }
        .mini-check { display: grid; place-items: center; width: 32px; height: 32px; flex: none; border-radius: 8px; background: var(--ink); color: var(--card); }
        .mini-check svg { width: 18px; height: 18px; }
        .mini-check path { stroke-dasharray: 26; stroke-dashoffset: 26; animation: drawCheck 4s ease-in-out infinite; }
        .mini-answer-lines { display: grid; flex: 1; gap: 7px; padding-top: 5px; }
        .mini-answer-lines span { display: block; height: 5px; border-radius: 2px; background: var(--line-strong); }
        .mini-answer-lines span:nth-child(2) { width: 82%; animation-delay: .15s; }
        .mini-answer-lines span:nth-child(3) { width: 55%; animation-delay: .3s; }
        .mini-cites { display: flex; gap: 8px; }
        .mini-cite { display: inline-flex; align-items: center; gap: 7px; flex: 1; min-width: 0; padding: 7px 9px 7px 7px; border-radius: 8px; background: var(--card); border: 1px solid var(--line); animation: citeGlow 3.4s ease-in-out infinite; }
        .mini-cite:nth-child(2) { animation-delay: 1.7s; }
        .mini-cite b { display: grid; place-items: center; width: 18px; height: 18px; flex: none; border-radius: 4px; background: var(--brand-soft); color: var(--ink); font: 700 9px/1 var(--mono); }
        .mini-cite i { display: block; height: 4px; flex: 1; border-radius: 2px; background: var(--line-strong); }

        /* Footer */
        .site-footer { position: relative; isolation: isolate; padding: 56px 0 28px; color: var(--ink); background: var(--surface); border-top: 1px solid var(--line); --focus: var(--ink); }
        .site-footer::before {
          content: ""; position: absolute; inset: 0; z-index: -1; opacity: 0; pointer-events: none;
          background:
            radial-gradient(50% 80% at 12% 30%, color-mix(in srgb, var(--tint-1) 14%, transparent), transparent 70%),
            radial-gradient(45% 75% at 88% 72%, color-mix(in srgb, var(--tint-2) 12%, transparent), transparent 70%);
        }
        .footer-grid { display: grid; grid-template-columns: 1.35fr .65fr .65fr; gap: 48px; padding-bottom: 36px; border-bottom: 1px solid var(--line); }
        .footer-brand .brand { color: var(--ink); }
        .footer-brand p { max-width: 330px; margin-top: 16px; color: var(--muted); font-size: 13.5px; line-height: 1.65; }
        .footer-title { margin-bottom: 14px; color: var(--ink); font-size: 11.5px; font-weight: 700; letter-spacing: .14em; text-transform: uppercase; }
        .footer-links { list-style: none; padding: 0; display: grid; gap: 10px; }
        .footer-links a { color: var(--muted); font-size: 13.5px; text-decoration: none; transition: color .2s; }
        .footer-links a:hover { color: var(--ink); text-decoration: underline; }
        .node-id { margin-top: 28px; padding: 18px 20px; border-radius: 12px; background: var(--card); border: 1px solid var(--line); }
        .node-id-head { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px 14px; }
        .node-id-head b { font-size: 11.5px; font-weight: 650; letter-spacing: .1em; text-transform: uppercase; color: var(--ink); }
        .node-id-head span { padding: 4px 9px; border-radius: 6px; border: 1px solid var(--line); background: var(--card-2); color: var(--muted); font: 650 10px/1.2 var(--mono); letter-spacing: .04em; }
        .did { display: block; margin-top: 11px; color: var(--ink-soft); font: 12.5px/1.68 var(--mono); overflow-wrap: anywhere; cursor: text; -webkit-user-select: all; user-select: all; }
        .node-id p { margin-top: 9px; color: var(--muted); font-size: 12px; line-height: 1.55; }
        .node-id code { color: var(--ink-soft); font-family: var(--mono); font-size: 11.5px; }
        .footer-bottom { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 10px 24px; padding-top: 22px; color: var(--muted); font-size: 12.5px; }
        .footer-bottom a { color: var(--muted); text-decoration: none; }
        .footer-bottom a:hover { color: var(--ink); text-decoration: underline; }

        /* Hover: large cards bloom and fade slowly, buttons and text react fast; inner card elements follow the card only */
        .brand { transition: color .55s ease; }
        .brand-mark { transition: background-color .55s ease, color .55s ease, box-shadow .55s ease; }
        .brand:hover { transition-duration: .3s; transition-delay: .3s; color: var(--tint-1); }
        .brand:hover .brand-mark { transition-duration: .3s; transition-delay: .3s; background: var(--tint-1); color: var(--bg); box-shadow: 0 0 0 4px var(--tint-bg); }
        .theme-switch label { transition: color .55s ease, background-color .55s ease; }
        .theme-switch label:hover { transition-duration: .3s; transition-delay: .3s; color: var(--tint-2); background: var(--tint-bg); }
        .header-link { transition: color .55s ease, background-color .55s ease, border-color .55s ease; }
        .header-link:hover { transition-duration: .3s; transition-delay: .3s; color: var(--tint-1); background: var(--tint-bg); border-color: var(--tint-line); }
        .header-docs:hover { color: var(--tint-1); background: var(--tint-bg); border-color: var(--tint-1); }
        .btn { transition: transform .55s ease, background-color .55s ease, border-color .55s ease, box-shadow .55s ease, color .55s ease; }
        .btn:hover { transition-duration: .3s; transition-delay: .3s; }
        .btn-primary:hover { background: var(--tint-1); color: var(--bg); }
        .btn-quick:hover { background: var(--tint-bg); border-color: var(--tint-2); color: var(--tint-2); }
        .btn-ghost:hover { background: var(--tint-bg); border-color: var(--tint-3); color: var(--tint-3); }
        .hero-pill { transition: border-color .55s ease, background-color .55s ease, color .55s ease; }
        .hero-pill .dot { transition: background-color .55s ease, box-shadow .55s ease; }
        .hero-pill:hover { transition-duration: .3s; transition-delay: .3s; border-color: var(--tint-2); color: var(--tint-2); background: var(--tint-bg); }
        .hero-pill:hover .dot { transition-duration: .3s; transition-delay: .3s; background: var(--tint-2); box-shadow: 0 0 0 3px var(--tint-bg); }
        .hero-note, .hero-note svg { transition: color .55s ease; }
        .hero-note:hover, .hero-note:hover svg { transition-duration: .3s; transition-delay: .3s; color: var(--tint-3); }
        .hero h1, .hero-lead, .section-head .h2 { transition: color .55s ease; }
        .hero h1:hover, .hero-lead:hover, .section-head .h2:hover { transition-duration: .3s; transition-delay: .3s; }
        .hero h1:hover, .section-head .h2:hover { color: var(--tint-1); }
        .hero-lead:hover { color: var(--tint-ink); }
        .hero h1 em, .section-head .h2 em { transition: filter .55s ease; }
        .hero h1:hover em, .section-head .h2:hover em { transition-duration: .3s; transition-delay: .3s; filter: brightness(1.18) saturate(1.35); }
        .footer-brand p, .footer-links a, .footer-title, .footer-bottom a { transition: color .55s ease; }
        .footer-brand:hover p, .footer-title:hover, .footer-links a:hover { transition-duration: .3s; transition-delay: .3s; color: var(--tint-1); }
        .footer-bottom a:hover { transition-duration: .3s; transition-delay: .3s; color: var(--tint-2); }

        /* Large cards: slow bloom on hover and slow fade back */
        .map-card {
          transition-property: --parcel, --zone-color, --hit-color, --road, --map-grid, --map-bg,
            --ink, --muted, --line, --line-strong, --card, --card-2, --brand-soft, --mark-bg;
          transition-duration: 1.5s; transition-timing-function: ease; transition-delay: 0s;
        }
        .map-card:hover {
          transition-duration: 1.15s; transition-delay: .55s;
          --ink: var(--tint-ink);
          --muted: var(--tint-1);
          --line: var(--tint-line);
          --line-strong: var(--tint-1);
          --card: var(--tint-surface);
          --card-2: var(--tint-bg);
          --map-bg: var(--tint-surface);
          --map-grid: var(--tint-line);
          --parcel: var(--tint-1);
          --zone-color: var(--tint-2);
          --hit-color: var(--tint-4);
          --road: var(--tint-3);
          --brand-soft: var(--tint-bg);
          --mark-bg: var(--tint-bg);
        }
        .visual-card {
          transition-property: transform, box-shadow, border-color, --card, --card-2,
            --line, --map-bg, --map-grid, --parcel, --zone-color, --hit-color, --brand-soft;
          transition-duration: 1.5s; transition-timing-function: ease; transition-delay: 0s;
        }
        .visual-card:hover {
          transition-duration: 1.15s; transition-delay: .55s;
          --card: var(--tint-surface);
          --card-2: var(--tint-bg);
          --line: var(--tint-line);
          --map-bg: var(--tint-surface);
          --map-grid: var(--tint-line);
          --parcel: var(--tint-1);
          --zone-color: var(--tint-2);
          --hit-color: var(--tint-4);
          --brand-soft: var(--tint-bg);
          border-color: var(--tint-line);
        }
        .node-id, .node-id .did, .node-id p, .node-id-head b { transition: border-color 1.5s ease, background-color 1.5s ease, color 1.5s ease; }
        .node-id-head span { transition: color 1.5s ease, border-color 1.5s ease, background-color 1.5s ease; }
        .node-id:hover { transition-duration: 1.15s; transition-delay: .55s; border-color: var(--tint-line); background: var(--tint-surface); }
        .node-id:hover .node-id-head b, .node-id:hover .did { transition-duration: 1.15s; transition-delay: .55s; color: var(--tint-1); }
        .node-id:hover p { transition-duration: 1.15s; transition-delay: .55s; color: var(--tint-ink); }
        .node-id:hover .node-id-head span { transition-duration: 1.15s; transition-delay: .55s; border-color: var(--tint-1); color: var(--tint-1); background: var(--tint-bg); }

        /* Inside a card only the card hover drives colours */
        .map-tabs label:hover { color: var(--muted); background: transparent; }
        .map-card .doc-row:hover { transform: none; border-color: var(--line); background: var(--card); box-shadow: none; }
        .map-card .doc-row.hit:hover { border-color: var(--ink); box-shadow: inset 3px 0 0 var(--ink); }
        /* Motion: only CSS, progressive reveal on scroll where supported */
        @keyframes pulse { 0%, 100% { opacity: 1; transform: scale(1); } 50% { opacity: .55; transform: scale(.82); } }
        @keyframes ping { 0% { transform: scale(.55); opacity: .65; } 80%, 100% { transform: scale(1.9); opacity: 0; } }
        @keyframes drift { from { transform: translate3d(0, 0, 0) scale(1); } to { transform: translate3d(-42px, 28px, 0) scale(1.08); } }
        @keyframes rise { from { opacity: 0; transform: translateY(28px) scale(.98); } to { opacity: 1; transform: none; } }
        @keyframes progress { from { transform: scaleX(0); } to { transform: scaleX(1); } }
        @keyframes sheen { 0%, 55% { left: -70%; } 85%, 100% { left: 130%; } }
        @keyframes shimmerText { from { background-position: 0% 50%; } to { background-position: 100% 50%; } }
        @keyframes contourMove { to { stroke-dashoffset: -440; } }
        @keyframes ripple { 0%, 100% { transform: scale(1); opacity: 1; } 50% { transform: scale(1.12); opacity: .45; } }
        @keyframes scan { 0%, 12% { transform: translateX(-100%); } 55%, 100% { transform: translateX(100%); } }
        @keyframes dashMove { to { stroke-dashoffset: -26; } }
        @keyframes floaty { 0%, 100% { transform: rotate(-1.2deg) translateY(0); } 50% { transform: rotate(-.6deg) translateY(-8px); } }
        @keyframes docScan { 0% { transform: translateY(-60px); opacity: 0; } 15%, 85% { opacity: 1; } 100% { transform: translateY(240px); opacity: 0; } }
        @keyframes linePulse { 0%, 100% { opacity: .65; } 50% { opacity: 1; } }
        @keyframes quoteGlow { 0%, 100% { opacity: .55; } 50% { opacity: 1; } }
        @keyframes drawCheck { 0% { stroke-dashoffset: 26; } 28%, 84% { stroke-dashoffset: 0; } 100% { stroke-dashoffset: 26; } }
        @keyframes citeGlow { 0%, 100% { border-color: var(--line); background: var(--card); } 50% { border-color: var(--ink); background: var(--brand-soft); } }
        @keyframes sectionBloom { 0% { opacity: 0; } 45% { opacity: .65; } 55% { opacity: .65; } 100% { opacity: 0; } }
        @supports (animation-timeline: view()) {
          @media (prefers-reduced-motion: no-preference) {
            .reveal { animation: rise linear both; animation-timeline: view(); animation-range: entry 0% cover 24%; }
            .visual-grid .visual-card:nth-child(2) { animation-range: entry 4% cover 28%; }
            .visual-grid .visual-card:nth-child(3) { animation-range: entry 8% cover 32%; }
            .hero-bg::after, .what::before, .site-footer::before { animation: sectionBloom linear both; animation-timeline: view(); }
          }
        }

        /* Responsive */
        @media (max-width: 1100px) {
          .hero { padding-top: 132px; }
          .hero-grid { grid-template-columns: minmax(0, 1fr); gap: 48px; }
          .hero-copy { max-width: 700px; }
          .hero h1 { font-size: clamp(2.75rem, 8vw, 4.8rem); }
          .hero-visual { width: min(100%, 720px); margin-inline: auto; }
          .float-card { right: 8px; bottom: 58px; }
        }
        @media (max-width: 980px) {
          .visual-grid { grid-template-columns: minmax(0, 1fr); }
          .visual-stage { aspect-ratio: 16 / 8.5; }
          .footer-grid { grid-template-columns: 1fr 1fr; }
          .footer-brand { grid-column: 1 / -1; }
        }
        @media (max-width: 720px) {
          .section { padding: 64px 0 72px; }
          .visual-card { border-radius: 12px; }
          .visual-stage { aspect-ratio: 16 / 9; border-radius: 9px; }
          .float-card { position: relative; right: auto; bottom: auto; width: auto; margin: 12px 2px 2px; transform: none; }
        }
        @media (max-width: 560px) {
          .wrap { width: min(100% - 28px, var(--wrap)); }
          .site-header { top: 8px; margin-top: 8px; }
          .header-inner { min-height: 54px; gap: 8px; padding: 5px 5px 5px 11px; border-radius: 12px; }
          .header-actions { gap: 6px; }
          .header-github { display: none; }
          .header-docs { width: 32px; height: 32px; padding: 0; justify-content: center; }
          .header-docs span { display: none; }
          .brand { gap: 8px; }
          .brand-mark { width: 29px; height: 29px; }
          .brand-mark svg { width: 16px; height: 16px; }
          .brand-text { font-size: 14.5px; }
          .brand-text small { font-size: 8px; letter-spacing: .14em; }
          .theme-switch { padding: 2px; gap: 0; }
          .theme-switch label { width: 24px; height: 24px; }
          .theme-switch label svg { width: 12px; height: 12px; }
          .btn-sm { min-height: 36px; padding: 0 11px; font-size: 12.5px; }
          .hero { margin-top: -64px; padding: 116px 0 90px; }
          .hero-pill { font-size: 10px; letter-spacing: .08em; padding: 6px 11px 6px 9px; }
          .hero h1 { margin-top: 21px; font-size: clamp(2.4rem, 11.5vw, 3.25rem); }
          .hero-lead { margin-top: 20px; }
          .hero-actions { margin-top: 26px; }
          .hero-actions .btn { flex: 1 1 auto; }
          .hero-note { font-size: 11.5px; }
          .map-card { padding: 10px; border-radius: 13px; }
          .map-top { flex-wrap: wrap; gap: 6px 8px; padding: 2px 3px 10px; font-size: 11px; }
          .map-window { gap: 8px; }
          .map-tabs { padding: 2px; font-size: 10px; margin-left: auto; }
          .map-tabs label { padding: 4px 8px; }
          .doc-panel, .rp-panel { padding: 11px; gap: 7px; border-radius: 9px; }
          .doc-list { gap: 6px; }
          .doc-row { grid-template-columns: 28px minmax(0, 1fr) auto; gap: 8px; padding: 7px 9px; border-radius: 8px; }
          .doc-ext { width: 28px; height: 28px; border-radius: 6px; font-size: 7.5px; }
          .doc-row div b { font-size: 11.5px; }
          .doc-row div span { display: none; }
          .doc-ver { font-size: 9px; }
          .mini-chip { padding: 3px 7px; font-size: 8.5px; }
          .panel-head { font-size: 10.5px; }
          .panel-foot { font-size: 9.5px; }
          .rp-q { font-size: 12.5px; }
          .rp-answer { padding: 8px 10px; font-size: 11px; line-height: 1.42; }
          .rp-cite { font-size: 9.5px; padding: 4px 8px 4px 5px; }
          .rp-cite b { width: 15px; height: 15px; }
          .doc-quote { padding: 7px 9px; font-size: 10px; border-radius: 8px; }
          .rp-facts { gap: 5px; }
          .rp-fact { padding: 6px 7px; font-size: 10px; border-radius: 7px; }
          .rp-fact small { font-size: 7.5px; margin-bottom: 3px; }
          .map-canvas { border-radius: 8px; }
          .map-label { padding: 5px 8px; font-size: 9.5px; gap: 5px; border-radius: 7px; }
          .map-label i { width: 6px; height: 6px; }
          .map-label.parcel { top: 5%; left: 3%; }
          .map-label.zone { top: 15%; right: 3%; }
          .map-label.hit { top: 41%; left: 50%; }
          .map-foot { padding: 11px 3px 2px; font-size: 10.5px; }
          .map-coords { display: none; }
          .float-card { margin-top: 10px; }
          .h2 { font-size: clamp(1.9rem, 8.4vw, 2.45rem); }
          .section-head { margin-bottom: 28px; }
          .visual-stage { aspect-ratio: 16 / 9.5; }
          .visual-card h3 { font-size: 19px; }
          .mini-doc, .mini-report { inset: 12px; }
          .footer-grid { grid-template-columns: minmax(0, 1fr); gap: 30px; }
          .footer-brand { grid-column: auto; }
          .node-id { padding: 16px; }
          .did { font-size: 11.5px; }
          .footer-bottom { align-items: flex-start; flex-direction: column; }
        }
        @media (prefers-reduced-motion: reduce) {
          html { scroll-behavior: auto; }
          *, *::before, *::after { animation: none !important; transition-duration: .01ms !important; transition-delay: 0s !important; }
        }
        </style>
        </head>
        <body>
        <a class="skip-link" href="#content">Перейти к содержанию</a>
        <div class="scroll-progress" aria-hidden="true"></div>
        <input class="theme-radio" type="radio" name="theme" id="theme-auto" checked>
        <input class="theme-radio" type="radio" name="theme" id="theme-light">
        <input class="theme-radio" type="radio" name="theme" id="theme-dark">

        <header class="site-header">
          <div class="wrap header-inner">
            <a class="brand" href="#top" aria-label="Геоконтекст — наверх">
              <span class="brand-mark" aria-hidden="true">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z"/><path d="M2 12a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 12"/><path d="M2 17a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 17"/></svg>
              </span>
              <span class="brand-text">Геоконтекст<small>от Cybercore</small></span>
            </a>
            <div class="header-actions">
              <div class="theme-switch" aria-label="Тема оформления">
                <label for="theme-auto" title="Тема как в системе" aria-label="Тема как в системе">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" aria-hidden="true"><circle cx="12" cy="12" r="8.5"/><path d="M12 3.5a8.5 8.5 0 0 1 0 17Z" fill="currentColor" stroke="none"/></svg>
                </label>
                <label for="theme-light" title="Светлая тема" aria-label="Светлая тема">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" aria-hidden="true"><circle cx="12" cy="12" r="4"/><path d="M12 2.5v2.2M12 19.3v2.2M4.6 4.6l1.6 1.6M17.8 17.8l1.6 1.6M2.5 12h2.2M19.3 12h2.2M4.6 19.4l1.6-1.6M17.8 6.2l1.6-1.6"/></svg>
                </label>
                <label for="theme-dark" title="Тёмная тема" aria-label="Тёмная тема">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M20 14.5A8.5 8.5 0 0 1 9.5 4 8.5 8.5 0 1 0 20 14.5Z"/></svg>
                </label>
              </div>
              <a class="header-link header-github" href="https://github.com/softqwak/geocontext" target="_blank" rel="noopener noreferrer" aria-label="Исходный код на GitHub">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M9 19c-4 1.5-4-2.5-6-3m12 6v-3.5c0-1 .1-1.4-.5-2 2.8-.3 5.5-1.4 5.5-6a4.6 4.6 0 0 0-1.3-3.2 4.2 4.2 0 0 0-.1-3.2s-1.1-.3-3.5 1.3a12.3 12.3 0 0 0-6.2 0C6.5 2.8 5.4 3.1 5.4 3.1a4.2 4.2 0 0 0-.1 3.2A4.6 4.6 0 0 0 4 9.5c0 4.6 2.7 5.7 5.5 6-.6.6-.6 1.2-.5 2V22"/></svg>
                <span>GitHub</span>
              </a>
              <a class="header-link header-docs" href="https://geocontext.ru/docs/" aria-label="Документация">
                <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.9" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M4 5.5A2.5 2.5 0 0 1 6.5 3H20v15H6.5A2.5 2.5 0 0 0 4 20.5V5.5Z"/><path d="M4 20.5A2.5 2.5 0 0 0 6.5 23H20v-5M8 7.5h8M8 11h5"/></svg>
                <span>Документация</span>
              </a>
              <a class="btn btn-primary btn-sm btn-cabinet" href="https://app.geocontext.ru/" aria-label="Войти в кабинет">Кабинет
                <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
              </a>
            </div>
          </div>
        </header>

        <main id="content">
          <section class="hero" id="top" aria-labelledby="hero-title">
            <div class="hero-bg" aria-hidden="true"><i class="orb orb-1"></i><i class="orb orb-2"></i></div>
            <svg class="hero-contours" viewBox="0 0 1440 860" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
              <g fill="none" stroke="currentColor" stroke-width="1.1">
                <path d="M-120 170C140 30 370 260 610 116 840-22 1010 250 1250 112c104-60 220-34 320-92" opacity=".5"/>
                <path d="M-130 248C130 112 350 340 600 198 830 68 990 348 1240 204c112-64 230-20 330-80" opacity=".38"/>
                <path d="M-120 330C120 200 340 420 590 280 820 150 980 440 1230 296c120-70 230-30 330-90" opacity=".28"/>
                <path d="M-120 670C170 560 390 760 650 640 890 528 1060 770 1300 640c90-50 180-20 270-70" opacity=".36"/>
                <path d="M-120 760C170 650 390 850 650 730 890 618 1060 860 1300 730c90-50 180-20 270-70" opacity=".24"/>
              </g>
              <g fill="none" stroke="currentColor" stroke-width="1.1" opacity=".16">
                <ellipse cx="1140" cy="170" rx="260" ry="128" transform="rotate(-12 1140 170)"/>
                <ellipse cx="1148" cy="190" rx="190" ry="88" transform="rotate(-12 1148 190)"/>
                <ellipse cx="1154" cy="206" rx="118" ry="50" transform="rotate(-12 1154 206)"/>
              </g>
              <g fill="currentColor" opacity=".32">
                <circle cx="152" cy="152" r="2.2"/><circle cx="1430" cy="452" r="2.2"/><circle cx="86" cy="610" r="2"/><circle cx="742" cy="40" r="1.8"/>
              </g>
            </svg>

            <div class="wrap hero-grid">
              <div class="hero-copy">
                <p class="hero-pill"><span class="dot" aria-hidden="true"></span>Открытый проект · MIT · 0.3.0-alpha.1</p>
                <h1 id="hero-title">Карта и документы —<br><em>проверяемый вывод</em></h1>
                <p class="hero-lead">Исследование объекта: геометрия на карте, цитаты из действующих редакций и отчёт с основаниями.</p>
                <div class="hero-actions">
                  <a class="btn btn-primary btn-cabinet" href="https://app.geocontext.ru/">Открыть кабинет
                    <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                  </a>
                  <a class="btn btn-quick" href="https://qwak.space/join" target="_blank" rel="noopener noreferrer">Зарегистрировать агента на хабе
                    <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                  </a>
                  <a class="btn btn-ghost" href="https://geocontext.ru/docs/">Документация
                    <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                  </a>
                </div>
                <p class="hero-note">
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3 5 6v5c0 4.4 2.9 7.6 7 10 4.1-2.4 7-5.6 7-10V6l-7-3Z"/><path d="m9 12 2 2 4-4"/></svg>
                  Вход через подтверждённого агента Cybercore
                </p>
              </div>

              <div class="hero-visual">
                <figure class="map-card">
                  <input class="tab-radio" type="radio" name="demo" id="demo-map" checked>
                  <input class="tab-radio" type="radio" name="demo" id="demo-docs">
                  <input class="tab-radio" type="radio" name="demo" id="demo-report">
                  <div class="map-top">
                    <span class="map-window"><span class="map-dots" aria-hidden="true"><i></i><i></i><i></i></span><strong>Исследование</strong><span>· демо</span></span>
                    <div class="map-tabs" aria-label="Разделы демо-исследования">
                      <label for="demo-map">Карта</label>
                      <label for="demo-docs">Документы</label>
                      <label for="demo-report">Отчёт</label>
                    </div>
                  </div>
                  <div class="map-body">
                  <div class="demo-panel panel-map">
                  <div class="map-canvas">
                    <svg viewBox="0 0 640 508" role="img" aria-labelledby="map-title map-desc">
                      <title id="map-title">Схема пересечения участка с зоной особого режима</title>
                      <desc id="map-desc">Демонстрационная карта: контур участка 47:14:1203001 пересекает зону 03. Область пересечения выделена штриховкой.</desc>
                      <defs>
                        <pattern id="grid" width="40" height="40" patternUnits="userSpaceOnUse">
                          <path class="map-grid-line" d="M40 0H0V40" fill="none"/>
                        </pattern>
                        <pattern id="hatch" width="9" height="9" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
                          <line class="map-hatch-line" x1="0" y1="0" x2="0" y2="9" stroke-width="2.6"/>
                        </pattern>
                        <clipPath id="parcel-clip">
                          <polygon points="126,134 322,98 388,226 338,374 160,388 102,252"/>
                        </clipPath>
                      </defs>
                      <rect class="map-terrain" width="640" height="508"/>
                      <rect width="640" height="508" fill="url(#grid)"/>
                      <g class="map-contours" fill="none" stroke-width="1">
                        <path d="M-20 74C84 28 154 72 234 44s132-10 184 24"/>
                        <path d="M-20 108C88 62 158 104 238 78s130-8 180 24"/>
                        <path d="M-20 142C92 98 160 138 244 112s124-8 176 22"/>
                        <path d="M430 470c48-46 116-28 148-72s70-62 104-58"/>
                        <path d="M426 506c50-46 114-30 148-74s72-64 104-60"/>
                      </g>
                      <g class="map-buildings">
                        <path d="M22 196 88 178l22 48-70 26z"/>
                        <path d="M24 278l62-18 24 50-70 24z"/>
                        <path d="M36 368l66-22 24 50-74 26z"/>
                        <path d="M446 64l78-10 12 56-84 12z"/>
                        <path d="M512 346l84-38 24 54-82 44z"/>
                      </g>
                      <g>
                        <path class="map-road-casing" d="M-10 430C88 392 136 332 198 330s112-42 154-102 96-116 176-124 104 6 148-20" stroke-width="8"/>
                        <path class="map-road" d="M-10 430C88 392 136 332 198 330s112-42 154-102 96-116 176-124 104 6 148-20" stroke-width="1.4"/>
                        <path class="map-road-casing" d="M436 520c-14-82 34-128 84-172s60-112 36-196 12-128 74-176" stroke-width="7"/>
                        <path class="map-road" d="M436 520c-14-82 34-128 84-172s60-112 36-196 12-128 74-176" stroke-width="1.3"/>
                      </g>
                      <path class="map-river-bank" d="M660 20c-70 40-104 76-98 124s-26 80-76 106-12 82-48 114-46 82-48 150" stroke-width="24"/>
                      <path class="map-river-line" d="M660 20c-70 40-104 76-98 124s-26 80-76 106-12 82-48 114-46 82-48 150" stroke-width="1.5"/>
                      <polygon class="map-zone" points="288,48 596,78 612,298 466,438 306,372 342,244 262,154"/>
                      <g clip-path="url(#parcel-clip)">
                        <polygon class="map-hit" points="288,48 596,78 612,298 466,438 306,372 342,244 262,154"/>
                        <polygon class="map-hit-hatch" points="288,48 596,78 612,298 466,438 306,372 342,244 262,154"/>
                      </g>
                      <polygon class="zone-flow" points="288,48 596,78 612,298 466,438 306,372 342,244 262,154"/>
                      <polygon class="map-parcel" points="126,134 322,98 388,226 338,374 160,388 102,252"/>
                      <g class="map-vertices">
                        <circle cx="126" cy="134" r="4.2"/><circle cx="322" cy="98" r="4.2"/><circle cx="388" cy="226" r="4.2"/><circle cx="338" cy="374" r="4.2"/><circle cx="160" cy="388" r="4.2"/><circle cx="102" cy="252" r="4.2"/>
                      </g>
                      <circle class="map-ping" cx="348" cy="236" r="23"/>
                      <circle class="map-ping-2" cx="348" cy="236" r="16"/>
                      <circle class="map-ping-3" cx="348" cy="236" r="16"/>
                      <circle class="map-hit-core" cx="348" cy="236" r="15"/>
                      <circle class="map-hit-dot" cx="348" cy="236" r="5.5"/>
                      <g class="map-scale" transform="translate(28 466)" stroke-width="1.4">
                        <path d="M0 0v7m0-3.5h64m0-3.5v7M32-2.5V2.5M64-2.5V2.5" opacity=".65"/>
                        <text x="0" y="24" font-family="Segoe UI, sans-serif" font-size="10.5" letter-spacing=".4">0</text>
                        <text x="28" y="24" font-family="Segoe UI, sans-serif" font-size="10.5" letter-spacing=".4">250</text>
                        <text x="58" y="24" font-family="Segoe UI, sans-serif" font-size="10.5" letter-spacing=".4">500 м</text>
                      </g>
                      <g transform="translate(592 456)">
                        <circle class="map-compass-disc" r="21"/>
                        <path class="map-compass-needle" d="M0-12 5 3 0 0-5 3Z"/>
                        <text class="map-compass-label" x="0" y="-15" text-anchor="middle" font-family="Segoe UI, sans-serif" font-size="9.5" font-weight="600">С</text>
                      </g>
                    </svg>
                    <span class="map-label parcel"><i aria-hidden="true"></i>Участок 47:14:1203001</span>
                    <span class="map-label zone"><i aria-hidden="true"></i>Зона 03 · особый режим</span>
                    <span class="map-label hit"><i aria-hidden="true"></i>Пересечение · 0,8 га</span>
                  </div>
                  <figcaption class="map-foot">
                    <span class="legend"><span><i class="sw-parcel"></i>Участок</span><span><i class="sw-zone"></i>Зона</span><span><i class="sw-hit"></i>Пересечение</span></span>
                    <span class="map-coords">57.63° N · 39.87° E</span>
                  </figcaption>
                  <div class="float-card" aria-label="Пример цитаты из документа">
                    <span class="float-tag">Документ · ред. 4</span>
                    <p>«В границах зоны ограничено размещение объектов…»</p>
                    <small><b>п. 4.2</b> · цитата привязана к источнику</small>
                  </div>
                  </div>

                  <div class="demo-panel panel-docs doc-panel">
                    <div class="panel-head"><span><strong>Библиотека</strong> · 3 источника</span><span class="mini-chip">ред. 4 активна</span></div>
                    <div class="doc-list">
                      <div class="doc-row hit">
                        <span class="doc-ext">PDF</span>
                        <div><b>Регламент зоны, ред. 4</b><span>п. 4.2 · «В границах зоны ограничено размещение объектов…»</span></div>
                        <span class="doc-ver">цитата</span>
                      </div>
                      <div class="doc-row">
                        <span class="doc-ext">JSON</span>
                        <div><b>Карта зон, слой 03</b><span>GeoJSON · контур зоны особого режима</span></div>
                        <span class="doc-ver">ред. 12</span>
                      </div>
                      <div class="doc-row">
                        <span class="doc-ext">PDF</span>
                        <div><b>Правила землепользования</b><span>раздел 2 · виды разрешённого использования</span></div>
                        <span class="doc-ver">ред. 7</span>
                      </div>
                    </div>
                    <div class="doc-quote"><b>Фрагмент · п. 4.2</b>«В границах зоны <mark>ограничено размещение объектов</mark> капитального строительства…»</div>
                    <div class="panel-foot"><span>Поиск по вашим источникам</span><span><b>1</b> цитата подтверждена</span></div>
                  </div>

                  <div class="demo-panel panel-report rp-panel">
                    <div class="panel-head"><span><strong>Отчёт</strong> · запуск № 18</span><span class="mini-chip">Готов</span></div>
                    <p class="rp-q">Какие ограничения действуют на участке в зоне 03?</p>
                    <div class="rp-answer"><em>Вывод</em>Участок частично попадает в зону с особым режимом: в границах пересечения действуют ограничения по виду использования территории.</div>
                    <div class="rp-cites">
                      <span class="rp-cite"><b>1</b>Регламент зоны, п. 4.2</span>
                      <span class="rp-cite"><b>2</b>Карта зон, слой 03</span>
                    </div>
                    <div class="rp-facts">
                      <div class="rp-fact"><small>Источников</small>2 редакции</div>
                      <div class="rp-fact"><small>Цитаты</small>проверены</div>
                      <div class="rp-fact"><small>Вычислитель</small>на выбор</div>
                    </div>
                    <div class="panel-foot"><span>Основания привязаны к редакциям</span><span>JSON · GeoJSON</span></div>
                  </div>
                  </div>
                </figure>
              </div>
            </div>
          </section>

          <section class="section what" id="features" aria-labelledby="features-title">
            <div class="wrap">
              <div class="section-head center reveal">
                <h2 class="h2" id="features-title">Карта и документы дают <em>проверяемый вывод</em></h2>
              </div>
              <div class="visual-grid">
                <article class="visual-card reveal">
                  <div class="visual-stage" aria-hidden="true">
                    <svg viewBox="0 0 400 250" role="presentation">
                      <defs>
                        <pattern id="mini-grid" width="28" height="28" patternUnits="userSpaceOnUse">
                          <path class="mini-grid-line" d="M28 0H0V28" fill="none"/>
                        </pattern>
                        <pattern id="mini-hatch" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
                          <line class="mini-hatch-line" x1="0" y1="0" x2="0" y2="8" stroke-width="2.4"/>
                        </pattern>
                        <clipPath id="mini-parcel-clip">
                          <polygon points="62,70 188,48 236,118 204,200 92,214 50,142"/>
                        </clipPath>
                      </defs>
                      <rect width="400" height="250" fill="url(#mini-grid)"/>
                      <polygon class="mini-zone-area" points="176,26 356,48 366,160 274,224 190,186 214,120 158,82"/>
                      <g clip-path="url(#mini-parcel-clip)">
                        <polygon class="mini-hit" points="176,26 356,48 366,160 274,224 190,186 214,120 158,82"/>
                        <polygon fill="url(#mini-hatch)" points="176,26 356,48 366,160 274,224 190,186 214,120 158,82"/>
                      </g>
                      <polygon class="mini-zone" points="176,26 356,48 366,160 274,224 190,186 214,120 158,82" fill="none"/>
                      <polygon class="mini-parcel" points="62,70 188,48 236,118 204,200 92,214 50,142"/>
                      <circle class="mini-ping" cx="212" cy="128" r="20"/>
                      <circle class="mini-hit-ring" cx="212" cy="128" r="16"/>
                      <circle class="mini-hit-dot" cx="212" cy="128" r="5.5"/>
                    </svg>
                  </div>
                  <h3>Пересечение</h3>
                  <p>Участок и зона на карте — с геометрией и версиями.</p>
                </article>
                <article class="visual-card reveal">
                  <div class="visual-stage" aria-hidden="true">
                    <div class="mini-doc">
                      <div class="mini-doc-top"><span class="mini-ext">PDF</span><span class="mini-ver">ред. 4</span></div>
                      <span class="mini-line w90"></span>
                      <span class="mini-line w75"></span>
                      <span class="mini-line w80"></span>
                      <div class="mini-quote">
                        <span class="w90"></span>
                        <span class="hl"></span>
                        <span class="w60"></span>
                      </div>
                      <i class="mini-scan"></i>
                    </div>
                  </div>
                  <h3>Цитата</h3>
                  <p>Нужный фрагмент из действующей редакции документа.</p>
                </article>
                <article class="visual-card reveal">
                  <div class="visual-stage" aria-hidden="true">
                    <div class="mini-report">
                      <div class="mini-answer">
                        <span class="mini-check"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"><path d="M5 12.5l4 4 9-9"/></svg></span>
                        <div class="mini-answer-lines"><span class="w90"></span><span></span><span></span></div>
                      </div>
                      <div class="mini-cites">
                        <span class="mini-cite"><b>1</b><i></i></span>
                        <span class="mini-cite"><b>2</b><i></i></span>
                      </div>
                    </div>
                  </div>
                  <h3>Вывод</h3>
                  <p>Основания, версии и ссылки на источники.</p>
                </article>
              </div>
            </div>
          </section>
        </main>

        <footer class="site-footer">
          <div class="wrap">
            <div class="footer-grid">
              <div class="footer-brand">
                <a class="brand" href="#top" aria-label="Геоконтекст — наверх">
                  <span class="brand-mark" aria-hidden="true">
                    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12.83 2.18a2 2 0 0 0-1.66 0L2.6 6.08a1 1 0 0 0 0 1.83l8.58 3.91a2 2 0 0 0 1.66 0l8.58-3.9a1 1 0 0 0 0-1.83z"/><path d="M2 12a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 12"/><path d="M2 17a1 1 0 0 0 .58.91l8.6 3.91a2 2 0 0 0 1.65 0l8.58-3.9A1 1 0 0 0 22 17"/></svg>
                  </span>
                  <span class="brand-text">Геоконтекст<small>от Cybercore</small></span>
                </a>
                <p>Карта, документы и проверяемый вывод. Открытый код, данные на вашем узле.</p>
              </div>
              <div>
                <p class="footer-title">Продукт</p>
                <ul class="footer-links">
                  <li><a class="btn-cabinet" href="https://app.geocontext.ru/">Кабинет</a></li>
                  <li><a href="https://geocontext.ru/docs/">Документация</a></li>
                  <li><a href="https://qwak.space/join" target="_blank" rel="noopener noreferrer">Зарегистрировать агента на хабе</a></li>
                </ul>
              </div>
              <div>
                <p class="footer-title">Код</p>
                <ul class="footer-links">
                  <li><a href="https://github.com/softqwak/geocontext" target="_blank" rel="noopener noreferrer">Исходный код</a></li>
                  <li><a href="https://github.com/softqwak/geocontext-distribution" target="_blank" rel="noopener noreferrer">Комплект поставки</a></li>
                  <li><a href="https://github.com/softqwak/geocontext/tree/main/docs" target="_blank" rel="noopener noreferrer">Документация в Git</a></li>
                  <li><a href="https://github.com/softqwak/geocontext/blob/main/LICENSE" target="_blank" rel="noopener noreferrer">Лицензия MIT</a></li>
                  <li><a href="https://github.com/softqwak/geocontext/issues" target="_blank" rel="noopener noreferrer">Вопросы и предложения</a></li>
                </ul>
              </div>
            </div>
            <div class="node-id">
              <div class="node-id-head"><b>Идентификатор публичного узла</b><span>DID · P-256</span></div>
              <code class="did">{{WebUtility.HtmlEncode(did)}}</code>
              <p>Постоянный идентификатор сервиса. Вход — через подтверждённого агента Cybercore по VIEWER-ASSERTION/2; callback: <code>https://app.geocontext.ru/auth/callback</code>.</p>
            </div>
            <div class="footer-bottom">
              <span>© 2026 Cybercore · MIT · 0.3.0-alpha.1 · в разработке</span>
              <span><a href="#top">Наверх ↑</a></span>
            </div>
          </div>
        </footer>
        </body>
        </html>
        """;
}
