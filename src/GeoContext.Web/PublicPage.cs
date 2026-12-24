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
        <meta name="theme-color" content="#041a15">
        <meta name="color-scheme" content="light dark">
        <link rel="canonical" href="https://geocontext.ru/">
        <link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 36 36'%3E%3Crect width='36' height='36' rx='10' fill='%2308786f'/%3E%3Ccircle cx='18' cy='18' r='8.5' fill='none' stroke='%23ffffff' stroke-width='2.4'/%3E%3Ccircle cx='18' cy='18' r='3.2' fill='%23ffffff'/%3E%3C/svg%3E">
        <meta property="og:type" content="website">
        <meta property="og:site_name" content="Геоконтекст">
        <meta property="og:locale" content="ru_RU">
        <meta property="og:title" content="Геоконтекст — карта, документы и проверяемый вывод">
        <meta property="og:description" content="Карта, документы с цитатами и проверяемый вывод — в одном исследовании.">
        <meta property="og:url" content="https://geocontext.ru/">
        <style>
        :root, :root:has(#theme-light:checked) {
          color-scheme: light;
          --bg: #f4f7f4;
          --surface: #eaf1ec;
          --card: #ffffff;
          --card-2: #f8fbf9;
          --ink: #0a201a;
          --ink-soft: #2d463e;
          --muted: #5c7269;
          --line: rgba(10, 32, 26, .09);
          --line-strong: rgba(10, 32, 26, .18);
          --brand: #0a7a5c;
          --brand-ink: #ffffff;
          --brand-2: #12a67c;
          --brand-soft: rgba(10, 122, 92, .09);
          --accent: #c8f23f;
          --accent-soft: rgba(200, 242, 63, .18);
          --accent-ink: #092117;
          --focus: #0a7a5c;
          --grad-text: linear-gradient(118deg, #0a7a5c 0%, #0e9f78 48%, #52b34a 100%);
          --grad-brand: linear-gradient(135deg, #0a7a5c 0%, #14ab80 100%);
          --shadow-sm: 0 1px 2px rgba(8, 28, 23, .05), 0 10px 26px -16px rgba(8, 28, 23, .22);
          --shadow: 0 1px 0 rgba(255, 255, 255, .8) inset, 0 34px 70px -34px rgba(8, 44, 34, .32);
          --hero-ink: #f3faf6;
          --hero-muted: #a9c4b9;
          --hero-line: rgba(230, 248, 240, .13);
          --display: "Inter", "Segoe UI Variable Display", "SF Pro Display", system-ui, -apple-system, "Helvetica Neue", Arial, sans-serif;
          --sans: "Inter", "Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, BlinkMacSystemFont, "Helvetica Neue", Arial, sans-serif;
          --mono: "JetBrains Mono", "Cascadia Code", "SF Mono", Consolas, "Liberation Mono", monospace;
          --wrap: 1180px;
        }
        @media (prefers-color-scheme: dark) {
          :root {
            color-scheme: dark;
            --bg: #06120f;
            --surface: #0a1a15;
            --card: #0d1f19;
            --card-2: #10261f;
            --ink: #eef7f2;
            --ink-soft: #c4d8cf;
            --muted: #90aaa0;
            --line: rgba(226, 245, 235, .1);
            --line-strong: rgba(226, 245, 235, .2);
            --brand: #67e0b2;
            --brand-ink: #082019;
            --brand-2: #9bf07a;
            --brand-soft: rgba(103, 224, 178, .12);
            --accent-soft: rgba(200, 242, 63, .12);
            --focus: #c8f23f;
            --grad-text: linear-gradient(118deg, #8ff0c8 0%, #c8f23f 100%);
            --shadow-sm: 0 1px 2px rgba(0, 0, 0, .4), 0 12px 28px -18px rgba(0, 0, 0, .7);
            --shadow: 0 1px 0 rgba(255, 255, 255, .05) inset, 0 34px 70px -34px rgba(0, 0, 0, .75);
          }
        }
        :root:has(#theme-dark:checked) {
          color-scheme: dark;
          --bg: #06120f;
          --surface: #0a1a15;
          --card: #0d1f19;
          --card-2: #10261f;
          --ink: #eef7f2;
          --ink-soft: #c4d8cf;
          --muted: #90aaa0;
          --line: rgba(226, 245, 235, .1);
          --line-strong: rgba(226, 245, 235, .2);
          --brand: #67e0b2;
          --brand-ink: #082019;
          --brand-2: #9bf07a;
          --brand-soft: rgba(103, 224, 178, .12);
          --accent-soft: rgba(200, 242, 63, .12);
          --focus: #c8f23f;
          --grad-text: linear-gradient(118deg, #8ff0c8 0%, #c8f23f 100%);
          --shadow-sm: 0 1px 2px rgba(0, 0, 0, .4), 0 12px 28px -18px rgba(0, 0, 0, .7);
          --shadow: 0 1px 0 rgba(255, 255, 255, .05) inset, 0 34px 70px -34px rgba(0, 0, 0, .75);
        }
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
        h1, h2, h3 { font-family: var(--display); font-weight: 700; line-height: 1.06; letter-spacing: -.038em; text-wrap: balance; }
        a { color: inherit; }
        svg { flex: none; }
        ::selection { background: var(--accent); color: #092117; }
        :focus-visible { outline: 3px solid var(--focus); outline-offset: 3px; border-radius: 10px; }
        .wrap { width: min(100% - 40px, var(--wrap)); margin-inline: auto; }
        .skip-link {
          position: fixed; top: -100px; left: 16px; z-index: 100;
          padding: 11px 18px; border-radius: 12px;
          background: var(--accent); color: var(--accent-ink);
          font-weight: 700; text-decoration: none;
        }
        .skip-link:focus { top: 14px; }

        /* Floating glass header */
        .site-header { position: sticky; top: 12px; z-index: 60; margin-top: 12px; --focus: var(--accent); }
        .header-inner {
          display: flex; align-items: center; gap: 18px; min-height: 62px; padding: 7px 8px 7px 18px;
          color: var(--hero-ink);
          background: rgba(5, 27, 22, .78);
          border: 1px solid rgba(240, 252, 246, .12);
          border-radius: 999px;
          -webkit-backdrop-filter: blur(20px) saturate(1.4); backdrop-filter: blur(20px) saturate(1.4);
          box-shadow: 0 24px 50px -22px rgba(0, 0, 0, .6), inset 0 1px 0 rgba(255, 255, 255, .08);
        }
        .brand { display: inline-flex; align-items: center; gap: 11px; text-decoration: none; flex: none; }
        .brand-mark {
          display: grid; place-items: center; width: 34px; height: 34px; flex: none;
          border-radius: 10px; background: var(--brand); color: var(--brand-ink);
          font-size: 19px; line-height: 1; font-weight: 700;
        }
        .brand-text { display: grid; line-height: 1.1; font-weight: 700; font-size: 16.5px; letter-spacing: -.01em; }
        .brand-text small { margin-top: 4px; color: var(--hero-muted); font-size: 9.5px; font-weight: 600; letter-spacing: .2em; text-transform: uppercase; }
        .header-actions { display: flex; align-items: center; gap: 8px; flex: none; margin-left: auto; }
        .theme-switch {
          display: inline-flex; align-items: center; gap: 2px; padding: 3px; border-radius: 999px;
          background: rgba(255, 255, 255, .06); border: 1px solid rgba(235, 250, 242, .12);
        }
        .theme-switch label {
          display: grid; place-items: center; width: 30px; height: 30px; border-radius: 50%;
          color: var(--hero-muted); cursor: pointer;
          transition: color .2s ease, background .2s ease, transform .2s ease;
        }
        .theme-switch label:hover { color: var(--hero-ink); background: rgba(255, 255, 255, .1); }
        .theme-switch label svg { width: 15px; height: 15px; }
        :root:has(#theme-auto:checked) label[for="theme-auto"],
        :root:has(#theme-light:checked) label[for="theme-light"],
        :root:has(#theme-dark:checked) label[for="theme-dark"] {
          background: var(--accent); color: #092117; box-shadow: 0 4px 12px -4px rgba(200, 242, 63, .6);
        }
        :root:has(#theme-auto:focus-visible) label[for="theme-auto"],
        :root:has(#theme-light:focus-visible) label[for="theme-light"],
        :root:has(#theme-dark:focus-visible) label[for="theme-dark"] {
          outline: 2px solid var(--accent); outline-offset: 2px;
        }
        .header-link {
          display: inline-flex; align-items: center; gap: 7px; padding: 9px 12px; border-radius: 999px;
          color: var(--hero-muted); font-size: 13.5px; font-weight: 550; text-decoration: none;
          transition: color .2s, background .2s;
        }
        .header-link:hover { color: var(--hero-ink); background: rgba(255, 255, 255, .08); }
        .header-link svg { width: 17px; height: 17px; }
        .header-docs { color: var(--accent); border: 1px solid rgba(200, 242, 63, .32); background: rgba(200, 242, 63, .07); }
        .header-docs:hover { color: #ddff8a; background: rgba(200, 242, 63, .15); border-color: rgba(200, 242, 63, .55); }
        .btn {
          position: relative; display: inline-flex; align-items: center; justify-content: center; gap: 9px;
          min-height: 52px; padding: 0 24px; border-radius: 999px;
          font-size: 15px; font-weight: 650; line-height: 1.2; letter-spacing: -.005em;
          text-align: center; text-decoration: none; white-space: nowrap;
          transition: transform .2s ease, background .2s ease, border-color .2s ease, box-shadow .2s ease, color .2s ease;
        }
        .btn-primary { overflow: hidden; isolation: isolate; }
        .btn-primary::after {
          content: ""; position: absolute; inset: -40% auto -40% -70%; z-index: -1; width: 46%;
          background: linear-gradient(100deg, transparent, rgba(255, 255, 255, .55), transparent);
          transform: skewX(-18deg); animation: sheen 5.5s ease-in-out infinite;
        }
        .btn svg { width: 17px; height: 17px; transition: transform .2s ease; }
        .btn-primary {
          color: var(--accent-ink);
          background: linear-gradient(135deg, #ddff80 0%, #c1f452 55%, #96e76c 100%);
          box-shadow: 0 16px 34px -14px rgba(190, 240, 90, .6), inset 0 1px 0 rgba(255, 255, 255, .55);
        }
        .btn-primary:hover { transform: translateY(-2px); box-shadow: 0 20px 40px -14px rgba(190, 240, 90, .78), inset 0 1px 0 rgba(255, 255, 255, .55); }
        .btn-primary:hover .arrow { transform: translate(2px, -2px); }
        .btn-ghost { color: var(--hero-ink); border: 1px solid rgba(235, 250, 242, .22); background: rgba(255, 255, 255, .06); -webkit-backdrop-filter: blur(8px); backdrop-filter: blur(8px); }
        .btn-ghost:hover { background: rgba(255, 255, 255, .12); border-color: rgba(235, 250, 242, .4); transform: translateY(-2px); }
        .btn-ghost:hover .down { transform: translateY(2px); }
        .btn-quick { color: #ebfbd6; border: 1px solid rgba(200, 242, 63, .45); background: rgba(200, 242, 63, .09); }
        .btn-quick:hover { background: rgba(200, 242, 63, .17); border-color: rgba(200, 242, 63, .8); transform: translateY(-2px); box-shadow: 0 14px 28px -18px rgba(200, 242, 63, .7); }
        .btn-quick:hover .dl { transform: translateY(2px); }
        .btn-quick:hover .arrow { transform: translate(2px, -2px); }
        .btn-sm { min-height: 44px; padding: 0 19px; font-size: 13.5px; }
        .scroll-progress {
          position: fixed; inset: 0 0 auto 0; z-index: 90; height: 3px; pointer-events: none;
          background: linear-gradient(90deg, #0a7a5c 0%, #c8f23f 55%, #7ef0c0 100%);
          transform-origin: 0 50%; transform: scaleX(0);
        }
        @supports (animation-timeline: scroll()) {
          @media (prefers-reduced-motion: no-preference) {
            .scroll-progress { animation: progress linear both; animation-timeline: scroll(root); }
          }
        }

        /* Hero */
        .hero {
          position: relative; isolation: isolate; overflow: hidden; margin-top: -74px;
          padding: 152px 0 138px; color: var(--hero-ink);
          background:
            radial-gradient(900px 560px at 84% 6%, rgba(200, 242, 63, .12), transparent 62%),
            radial-gradient(760px 580px at 0% 100%, rgba(34, 170, 130, .22), transparent 68%),
            linear-gradient(160deg, #03140f 0%, #06281f 48%, #041a15 100%);
          --focus: var(--accent);
        }
        .hero-bg { position: absolute; inset: 0; z-index: -2; pointer-events: none; }
        .hero-bg::before {
          content: ""; position: absolute; inset: 0;
          background-image:
            linear-gradient(rgba(210, 245, 230, .05) 1px, transparent 1px),
            linear-gradient(90deg, rgba(210, 245, 230, .05) 1px, transparent 1px);
          background-size: 64px 64px;
          -webkit-mask-image: radial-gradient(ellipse 85% 72% at 50% 36%, #000 18%, transparent 76%);
          mask-image: radial-gradient(ellipse 85% 72% at 50% 36%, #000 18%, transparent 76%);
        }
        .orb { position: absolute; border-radius: 50%; filter: blur(90px); opacity: .5; }
        .orb-1 { width: 500px; height: 500px; right: -90px; top: -150px; background: radial-gradient(circle, rgba(200, 242, 63, .55), transparent 65%); animation: drift 16s ease-in-out infinite alternate; }
        .orb-2 { width: 560px; height: 560px; left: -170px; bottom: -240px; background: radial-gradient(circle, rgba(40, 190, 144, .55), transparent 65%); animation: drift 20s ease-in-out infinite alternate-reverse; }
        .hero-contours { position: absolute; inset: 0; z-index: -1; width: 100%; height: 100%; pointer-events: none; opacity: .8; }
        .hero-contours > g:first-child path { stroke-dasharray: 26 18; animation: contourMove 30s linear infinite; }
        .hero-contours > g:first-child path:nth-child(2n) { animation-duration: 42s; animation-direction: reverse; }
        .hero-contours > g:nth-child(2) ellipse { transform-box: fill-box; transform-origin: center; animation: ripple 9s ease-in-out infinite; }
        .hero-contours > g:nth-child(2) ellipse:nth-child(2) { animation-delay: 1.2s; }
        .hero-contours > g:nth-child(2) ellipse:nth-child(3) { animation-delay: 2.4s; }
        .hero-grid { display: grid; grid-template-columns: minmax(0, .86fr) minmax(0, 1.14fr); gap: 52px; align-items: center; }
        .hero-pill {
          display: inline-flex; align-items: center; gap: 10px; padding: 8px 15px 8px 11px;
          border: 1px solid var(--hero-line); border-radius: 999px; background: rgba(255, 255, 255, .055);
          color: #dceee6; font-size: 11.5px; font-weight: 700; letter-spacing: .12em; text-transform: uppercase;
        }
        .hero-pill .dot { width: 8px; height: 8px; border-radius: 50%; background: var(--accent); box-shadow: 0 0 0 4px rgba(200, 242, 63, .16); animation: pulse 2.8s ease-in-out infinite; }
        .hero h1 { margin-top: 26px; font-size: clamp(2.9rem, 5.5vw, 5.2rem); font-weight: 800; line-height: .98; letter-spacing: -.048em; color: #f6fbf8; }
        .hero h1 em {
          font-style: normal; color: #c8f23f;
          background: linear-gradient(100deg, #d9ff7a 0%, #86f2c2 40%, #d9ff7a 80%);
          background-size: 220% 100%;
          -webkit-background-clip: text; background-clip: text;
          -webkit-text-fill-color: transparent;
          animation: shimmerText 7s ease-in-out infinite alternate;
        }
        .hero-lead { margin-top: 25px; max-width: 520px; color: var(--hero-muted); font-size: clamp(1.02rem, 1.3vw, 1.17rem); line-height: 1.6; }
        .hero-actions { display: flex; flex-wrap: wrap; gap: 12px; margin-top: 32px; }
        .hero-note { display: inline-flex; align-items: center; gap: 8px; margin-top: 22px; color: #9eb8ac; font-size: 12.5px; }
        .hero-note svg { width: 16px; height: 16px; color: var(--accent); }

        .hero-visual { position: relative; min-width: 0; }
        .hero-visual::before { content: ""; position: absolute; inset: 10% -8% -12% -8%; z-index: -1; border-radius: 44px; background: linear-gradient(135deg, rgba(200, 242, 63, .3), rgba(40, 190, 144, .2)); filter: blur(48px); opacity: .75; }
        .map-card {
          position: relative; padding: 14px; border-radius: 28px;
          background: linear-gradient(180deg, rgba(18, 62, 51, .86) 0%, rgba(7, 36, 29, .94) 100%);
          border: 1px solid rgba(225, 245, 235, .16);
          box-shadow: 0 50px 100px -36px rgba(0, 0, 0, .8), inset 0 1px 0 rgba(255, 255, 255, .1);
          -webkit-backdrop-filter: blur(14px); backdrop-filter: blur(14px);
        }
        .map-top { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 3px 5px 13px; color: #b8d0c5; font-size: 12px; }
        .map-top strong { color: #f0f6f2; font-weight: 650; }
        .map-window { display: inline-flex; align-items: center; gap: 10px; white-space: nowrap; }
        .map-dots { display: inline-flex; gap: 5px; }
        .map-dots i { width: 8px; height: 8px; border-radius: 50%; background: rgba(235, 250, 242, .22); }
        .map-dots i:first-child { background: #c8f23f; }
        .map-tabs { display: inline-flex; gap: 2px; padding: 3px; border-radius: 999px; background: rgba(255, 255, 255, .06); border: 1px solid rgba(235, 250, 242, .1); font-size: 11px; font-weight: 600; color: #9fbab0; }
        .map-tabs label { padding: 5px 11px; border-radius: 999px; white-space: nowrap; cursor: pointer; transition: background .25s ease, color .25s ease; }
        .map-tabs label:hover { color: #e8f5ee; background: rgba(255, 255, 255, .07); }
        .tab-radio { position: absolute; width: 1px; height: 1px; opacity: 0; pointer-events: none; }
        #demo-map:checked ~ .map-top label[for="demo-map"],
        #demo-docs:checked ~ .map-top label[for="demo-docs"],
        #demo-report:checked ~ .map-top label[for="demo-report"] { background: rgba(200, 242, 63, .18); color: #ddff8a; }
        #demo-map:focus-visible ~ .map-top label[for="demo-map"],
        #demo-docs:focus-visible ~ .map-top label[for="demo-docs"],
        #demo-report:focus-visible ~ .map-top label[for="demo-report"] { outline: 2px solid var(--accent); outline-offset: 2px; }
        .map-body { display: grid; }
        .demo-panel {
          grid-area: 1 / 1; min-width: 0; position: relative;
          opacity: 0; visibility: hidden; transform: translateY(12px) scale(.985);
          transition: opacity .4s ease, transform .5s cubic-bezier(.2, .7, .2, 1), visibility .4s;
        }
        #demo-map:checked ~ .map-body .panel-map,
        #demo-docs:checked ~ .map-body .panel-docs,
        #demo-report:checked ~ .map-body .panel-report { opacity: 1; visibility: visible; transform: none; }
        .map-canvas { position: relative; aspect-ratio: 640 / 508; overflow: hidden; border-radius: 18px; border: 1px solid rgba(255, 255, 255, .08); background: #08241e; }
        .map-canvas > svg { display: block; width: 100%; height: 100%; }
        .map-canvas::after {
          content: ""; position: absolute; inset: 0; pointer-events: none;
          background: linear-gradient(105deg, transparent 42%, rgba(200, 242, 63, .12) 50%, transparent 58%);
          transform: translateX(-100%); animation: scan 7s ease-in-out infinite;
        }
        .zone-flow { stroke-dasharray: 7 6; animation: dashMove 1.6s linear infinite; }
        .map-ping, .mini-ping { transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; }
        .mini-ping { transform-origin: 212px 128px; }
        .map-ping-2 { transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; animation-delay: 1.1s; }
        .map-ping-3 { transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; animation-delay: 2.2s; }
        .map-label {
          position: absolute; display: inline-flex; align-items: center; gap: 7px;
          padding: 6px 11px; border-radius: 999px; white-space: nowrap;
          background: rgba(4, 24, 20, .82); border: 1px solid rgba(223, 242, 233, .16);
          color: #eaf3ee; font-size: 11px; font-weight: 600; line-height: 1.2; letter-spacing: .01em;
          box-shadow: 0 8px 20px rgba(0, 0, 0, .28);
          -webkit-backdrop-filter: blur(8px); backdrop-filter: blur(8px);
        }
        .map-label i { width: 7px; height: 7px; border-radius: 50%; flex: none; }
        .map-label.parcel { top: 10.5%; left: 6%; }
        .map-label.parcel i { background: var(--accent); }
        .map-label.zone { top: 11%; right: 5%; }
        .map-label.zone i { background: #ffc56f; }
        .map-label.hit { top: 37%; left: 57.5%; color: #ffe6a9; border-color: rgba(255, 213, 110, .34); }
        .map-label.hit i { background: #ffd56e; box-shadow: 0 0 0 3px rgba(255, 213, 110, .18); }
        .map-foot { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px 14px; padding: 13px 5px 2px; color: #a9c3b7; font-size: 11.5px; }
        .legend { display: flex; flex-wrap: wrap; gap: 7px 14px; }
        .legend span { display: inline-flex; align-items: center; gap: 6px; white-space: nowrap; }
        .legend i { width: 9px; height: 9px; border-radius: 3px; flex: none; }
        .sw-parcel { background: rgba(200, 242, 63, .88); }
        .sw-zone { background: #ffc56f; }
        .sw-hit { background: #ffe08a; }
        .map-coords { font-family: var(--mono); font-size: 10.5px; letter-spacing: .03em; color: #89a99b; white-space: nowrap; }
        .float-card {
          position: absolute; right: -18px; bottom: 52px; z-index: 3; width: 268px; padding: 17px 18px 16px;
          border-radius: 20px; background: rgba(252, 250, 243, .97); color: #13271f; border: 1px solid rgba(255, 255, 255, .85);
          box-shadow: 0 30px 60px -20px rgba(0, 0, 0, .65);
          transform: rotate(-1.4deg);
          animation: floaty 6.5s ease-in-out infinite;
        }
        .float-tag { display: inline-flex; align-items: center; gap: 6px; padding: 4px 10px; border-radius: 999px; background: #e2efe7; color: #0a6149; font-size: 10px; font-weight: 700; letter-spacing: .09em; text-transform: uppercase; }
        .float-card p { margin: 10px 0 9px; font: 600 16.5px/1.36 var(--sans); letter-spacing: -.022em; }
        .float-card small { display: block; color: #5b6d65; font-size: 11.5px; line-height: 1.45; }
        .float-card small b { color: #0a6149; font-weight: 650; }

        /* Demo panels: documents and report */
        .doc-panel, .rp-panel {
          display: flex; flex-direction: column; gap: 10px; padding: 15px; min-height: 100%;
          border-radius: 18px; border: 1px solid rgba(255, 255, 255, .08); color: #e7f3ed;
          background:
            radial-gradient(420px 200px at 100% 0%, rgba(200, 242, 63, .1), transparent 70%),
            #08241e;
        }
        .panel-head { display: flex; align-items: center; justify-content: space-between; gap: 10px; color: #9fbab0; font-size: 11.5px; padding: 1px 2px 2px; }
        .panel-head strong { color: #f0f6f2; font-weight: 600; }
        .mini-chip { display: inline-flex; align-items: center; gap: 5px; padding: 4px 9px; border-radius: 999px; background: rgba(200, 242, 63, .15); color: #ddff8a; font-size: 9.5px; font-weight: 700; letter-spacing: .06em; text-transform: uppercase; white-space: nowrap; }
        .doc-list { display: grid; gap: 8px; }
        .doc-row {
          display: grid; grid-template-columns: 34px minmax(0, 1fr) auto; gap: 11px; align-items: center;
          padding: 9px 12px; border-radius: 13px; background: rgba(255, 255, 255, .045); border: 1px solid rgba(255, 255, 255, .07);
          transition: background .25s ease, border-color .25s ease, transform .25s ease;
        }
        .doc-row:hover { background: rgba(255, 255, 255, .08); transform: translateX(3px); }
        .doc-row.hit { border-color: rgba(200, 242, 63, .36); background: linear-gradient(120deg, rgba(200, 242, 63, .14), rgba(255, 255, 255, .035)); }
        .doc-ext { display: grid; place-items: center; width: 34px; height: 34px; border-radius: 10px; background: rgba(255, 255, 255, .07); color: #cfe4da; font: 700 8.5px/1 var(--mono); letter-spacing: .04em; }
        .doc-row.hit .doc-ext { background: var(--accent); color: #092117; }
        .doc-row div b { display: block; color: #f0f6f2; font-size: 12.5px; font-weight: 600; line-height: 1.3; }
        .doc-row div span { display: block; margin-top: 2px; color: #93ada2; font-size: 11px; line-height: 1.35; }
        .doc-ver { justify-self: end; color: #a9c3b7; font: 600 10px/1 var(--mono); white-space: nowrap; }
        .panel-foot { display: flex; align-items: center; justify-content: space-between; gap: 10px; margin-top: auto; padding: 2px 2px 0; color: #8fa99e; font-size: 10.5px; }
        .panel-foot b { color: var(--accent); font-weight: 600; }
        .doc-quote { padding: 10px 12px; border-radius: 13px; background: rgba(200, 242, 63, .07); border: 1px dashed rgba(200, 242, 63, .3); color: #cfe0d7; font-size: 11.5px; line-height: 1.5; }
        .doc-quote b { display: block; margin-bottom: 4px; color: var(--accent); font: 700 9.5px/1 var(--sans); letter-spacing: .12em; text-transform: uppercase; }
        .doc-quote mark { background: rgba(200, 242, 63, .22); color: #f2ffd0; border-radius: 4px; padding: 0 3px; }
        .rp-facts { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 8px; }
        .rp-fact { padding: 9px 10px; border-radius: 12px; background: rgba(255, 255, 255, .045); border: 1px solid rgba(255, 255, 255, .07); color: #e4f1ea; font-size: 11.5px; font-weight: 600; line-height: 1.25; }
        .rp-fact small { display: block; margin-bottom: 4px; color: #8fa99e; font: 600 8.5px/1.2 var(--sans); letter-spacing: .1em; text-transform: uppercase; }
        .rp-q { color: #f2f8f4; font-size: clamp(13.5px, 1.45vw, 16px); font-weight: 650; line-height: 1.3; letter-spacing: -.015em; }
        .rp-answer { padding: 11px 13px; border-radius: 13px; background: rgba(255, 255, 255, .05); border: 1px solid rgba(255, 255, 255, .08); color: #cfe0d7; font-size: 12px; line-height: 1.5; }
        .rp-answer em { display: block; margin-bottom: 4px; color: var(--accent); font: 700 9.5px/1 var(--sans); font-style: normal; letter-spacing: .12em; text-transform: uppercase; }
        .rp-cites { display: flex; flex-wrap: wrap; gap: 6px; }
        .rp-cite { display: inline-flex; align-items: center; gap: 6px; padding: 5px 10px 5px 6px; border-radius: 999px; background: rgba(255, 255, 255, .055); border: 1px solid rgba(255, 255, 255, .08); color: #cfe0d7; font-size: 10.5px; font-weight: 600; white-space: nowrap; }
        .rp-cite b { display: grid; place-items: center; width: 17px; height: 17px; border-radius: 50%; background: rgba(200, 242, 63, .16); color: var(--accent); font: 700 9px/1 var(--mono); }

        /* Sections */
        .section { padding: 84px 0 92px; }
        .section-head { max-width: 780px; margin-bottom: 34px; }
        .section-head.center { margin-inline: auto; text-align: center; }
        .h2 { font-size: clamp(2.05rem, 3.9vw, 3.3rem); line-height: 1.05; letter-spacing: -.042em; }
        .h2 em {
          font-style: normal; color: var(--brand);
          background: var(--grad-text); -webkit-background-clip: text; background-clip: text; -webkit-text-fill-color: transparent;
        }

        /* Animated visual explainers */
        .what { background: var(--surface); border-top: 1px solid var(--line); border-bottom: 1px solid var(--line); }
        .visual-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 18px; }
        .visual-card {
          display: flex; flex-direction: column; padding: 16px;
          border-radius: 28px; background: linear-gradient(180deg, var(--card) 0%, var(--card-2) 100%);
          border: 1px solid var(--line);
          transition: transform .25s ease, box-shadow .25s ease, border-color .25s ease;
        }
        .visual-card:hover { transform: translateY(-5px); box-shadow: var(--shadow); border-color: var(--line-strong); }
        .visual-stage {
          position: relative; aspect-ratio: 16 / 11; margin-bottom: 16px; border-radius: 20px; overflow: hidden;
          border: 1px solid rgba(225, 245, 235, .13);
          background:
            radial-gradient(260px 160px at 85% 10%, rgba(200, 242, 63, .13), transparent 68%),
            linear-gradient(160deg, #0a2b23 0%, #061c17 100%);
          box-shadow: inset 0 1px 0 rgba(255, 255, 255, .07);
        }
        .visual-stage > svg { display: block; width: 100%; height: 100%; }
        .visual-card h3 { margin-bottom: 7px; padding-inline: 4px; font-size: 24px; letter-spacing: -.028em; }
        .visual-card p { padding: 0 4px 4px; color: var(--muted); font-size: 14.5px; line-height: 1.58; }
        .mini-zone { stroke-dasharray: 7 6; animation: dashMove 1.6s linear infinite; }
        .visual-stage::after {
          content: ""; position: absolute; inset: 0; pointer-events: none;
          background: linear-gradient(105deg, transparent 44%, rgba(200, 242, 63, .1) 50%, transparent 56%);
          transform: translateX(-100%); animation: scan 7s ease-in-out infinite;
        }
        .mini-doc { position: absolute; inset: 18px; display: flex; flex-direction: column; gap: 8px; padding: 14px; border-radius: 14px; background: rgba(255, 255, 255, .045); border: 1px solid rgba(255, 255, 255, .08); overflow: hidden; }
        .mini-doc-top { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding-bottom: 4px; }
        .mini-ext { padding: 4px 7px; border-radius: 7px; background: var(--accent); color: #092117; font: 700 8px/1 var(--mono); letter-spacing: .04em; }
        .mini-ver { color: #9db9ad; font: 600 9.5px/1 var(--mono); }
        .mini-line { height: 6px; border-radius: 99px; background: rgba(225, 245, 235, .16); }
        .w90 { width: 90%; } .w80 { width: 80%; } .w75 { width: 75%; } .w70 { width: 70%; } .w60 { width: 60%; } .w48 { width: 48%; }
        .mini-line, .mini-answer-lines span { animation: linePulse 4.2s ease-in-out infinite; }
        .mini-doc .w75 { animation-delay: .2s; }
        .mini-doc .w90 { animation-delay: .4s; }
        .mini-quote { position: relative; display: grid; gap: 6px; margin-top: auto; padding: 10px 11px; border-radius: 11px; background: rgba(200, 242, 63, .07); border: 1px dashed rgba(200, 242, 63, .32); overflow: hidden; }
        .mini-quote span { display: block; height: 5px; border-radius: 99px; background: rgba(225, 245, 235, .2); }
        .mini-quote .hl { width: 86%; background: rgba(200, 242, 63, .62); animation: quoteGlow 3.2s ease-in-out infinite; }
        .mini-scan { position: absolute; left: 0; right: 0; top: 0; height: 46px; pointer-events: none; background: linear-gradient(180deg, transparent, rgba(200, 242, 63, .2), transparent); animation: docScan 4.2s ease-in-out infinite; }
        .mini-report { position: absolute; inset: 18px; display: flex; flex-direction: column; gap: 10px; }
        .mini-answer { display: flex; align-items: flex-start; gap: 11px; flex: 1; padding: 14px; border-radius: 14px; background: rgba(255, 255, 255, .05); border: 1px solid rgba(255, 255, 255, .08); }
        .mini-check { display: grid; place-items: center; width: 32px; height: 32px; flex: none; border-radius: 50%; background: rgba(200, 242, 63, .14); color: var(--accent); }
        .mini-check svg { width: 19px; height: 19px; }
        .mini-check path { stroke-dasharray: 26; stroke-dashoffset: 26; animation: drawCheck 4s ease-in-out infinite; }
        .mini-answer-lines { display: grid; flex: 1; gap: 7px; padding-top: 5px; }
        .mini-answer-lines span { display: block; height: 6px; border-radius: 99px; background: rgba(225, 245, 235, .17); }
        .mini-answer-lines span:nth-child(2) { width: 82%; animation-delay: .15s; }
        .mini-answer-lines span:nth-child(3) { width: 55%; animation-delay: .3s; }
        .mini-cites { display: flex; gap: 8px; }
        .mini-cite { display: inline-flex; align-items: center; gap: 7px; flex: 1; min-width: 0; padding: 7px 9px 7px 7px; border-radius: 999px; background: rgba(255, 255, 255, .055); border: 1px solid rgba(255, 255, 255, .08); animation: citeGlow 3.4s ease-in-out infinite; }
        .mini-cite:nth-child(2) { animation-delay: 1.7s; }
        .mini-cite b { display: grid; place-items: center; width: 18px; height: 18px; flex: none; border-radius: 50%; background: rgba(200, 242, 63, .16); color: var(--accent); font: 700 9px/1 var(--mono); }
        .mini-cite i { display: block; height: 4px; flex: 1; border-radius: 99px; background: rgba(225, 245, 235, .2); }

        /* Footer */
        .site-footer { padding: 62px 0 28px; color: #d8e7df; background: #03130f; border-top: 1px solid rgba(235, 250, 242, .08); --focus: var(--accent); }
        .footer-grid { display: grid; grid-template-columns: 1.35fr .65fr .65fr; gap: 48px; padding-bottom: 38px; border-bottom: 1px solid rgba(235, 250, 242, .1); }
        .footer-brand .brand { color: #f2f7f3; }
        .footer-brand p { max-width: 330px; margin-top: 18px; color: #98b1a5; font-size: 13.5px; line-height: 1.65; }
        .footer-title { margin-bottom: 16px; color: #f2f7f3; font-size: 11.5px; font-weight: 700; letter-spacing: .14em; text-transform: uppercase; }
        .footer-links { list-style: none; padding: 0; display: grid; gap: 10px; }
        .footer-links a { color: #a9c1b5; font-size: 13.5px; text-decoration: none; transition: color .2s; }
        .footer-links a:hover { color: var(--accent); }
        .node-id { margin-top: 32px; padding: 21px 23px; border-radius: 20px; background: rgba(255, 255, 255, .04); border: 1px solid rgba(235, 250, 242, .1); }
        .node-id-head { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px 14px; }
        .node-id-head b { font-size: 12px; font-weight: 650; letter-spacing: .1em; text-transform: uppercase; color: #dbeae2; }
        .node-id-head span { padding: 4px 10px; border-radius: 999px; border: 1px solid rgba(200, 242, 63, .28); color: var(--accent); font: 650 10px/1.2 var(--mono); letter-spacing: .04em; }
        .did { display: block; margin-top: 11px; color: #cbdcd3; font: 12.5px/1.68 var(--mono); overflow-wrap: anywhere; cursor: text; -webkit-user-select: all; user-select: all; }
        .node-id p { margin-top: 9px; color: #89a499; font-size: 12px; line-height: 1.55; }
        .node-id code { color: #b6cdc1; font-family: var(--mono); font-size: 11.5px; }
        .footer-bottom { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 10px 24px; padding-top: 24px; color: #839e93; font-size: 12.5px; }
        .footer-bottom a { color: #a9c1b5; text-decoration: none; }
        .footer-bottom a:hover { color: var(--accent); }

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
        @keyframes floaty { 0%, 100% { transform: rotate(-1.4deg) translateY(0); } 50% { transform: rotate(-.6deg) translateY(-8px); } }
        @keyframes docScan { 0% { transform: translateY(-60px); opacity: 0; } 15%, 85% { opacity: 1; } 100% { transform: translateY(240px); opacity: 0; } }
        @keyframes linePulse { 0%, 100% { opacity: .65; } 50% { opacity: 1; } }
        @keyframes quoteGlow { 0%, 100% { opacity: .55; } 50% { opacity: 1; } }
        @keyframes drawCheck { 0% { stroke-dashoffset: 26; } 28%, 84% { stroke-dashoffset: 0; } 100% { stroke-dashoffset: 26; } }
        @keyframes citeGlow { 0%, 100% { border-color: rgba(255, 255, 255, .08); background: rgba(255, 255, 255, .055); } 50% { border-color: rgba(200, 242, 63, .45); background: rgba(200, 242, 63, .09); } }
        @supports (animation-timeline: view()) {
          @media (prefers-reduced-motion: no-preference) {
            .reveal { animation: rise linear both; animation-timeline: view(); animation-range: entry 0% cover 24%; }
            .visual-grid .visual-card:nth-child(2) { animation-range: entry 4% cover 28%; }
            .visual-grid .visual-card:nth-child(3) { animation-range: entry 8% cover 32%; }
          }
        }

        /* Responsive */
        @media (max-width: 1100px) {
          .hero { padding-top: 132px; }
          .hero-grid { grid-template-columns: minmax(0, 1fr); gap: 48px; }
          .hero-copy { max-width: 700px; }
          .hero h1 { font-size: clamp(2.9rem, 8.2vw, 5rem); }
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
          .visual-card { border-radius: 22px; }
          .visual-stage { aspect-ratio: 16 / 9; border-radius: 16px; }
          .float-card { position: relative; right: auto; bottom: auto; width: auto; margin: 12px 2px 2px; transform: none; }
        }
        @media (max-width: 560px) {
          .wrap { width: min(100% - 28px, var(--wrap)); }
          .site-header { top: 8px; margin-top: 8px; }
          .header-inner { min-height: 54px; gap: 8px; padding: 5px 5px 5px 12px; }
          .header-actions { gap: 6px; }
          .header-github { display: none; }
          .header-docs { width: 32px; height: 32px; padding: 0; justify-content: center; }
          .header-docs span { display: none; }
          .brand { gap: 8px; }
          .brand-mark { width: 29px; height: 29px; border-radius: 8px; font-size: 16px; }
          .brand-text { font-size: 14.5px; }
          .brand-text small { font-size: 8px; letter-spacing: .14em; }
          .theme-switch { padding: 2px; gap: 0; }
          .theme-switch label { width: 25px; height: 25px; }
          .theme-switch label svg { width: 13px; height: 13px; }
          .btn-sm { min-height: 38px; padding: 0 12px; font-size: 12.5px; }
          .hero { margin-top: -64px; padding: 116px 0 90px; }
          .hero-pill { font-size: 10px; letter-spacing: .08em; padding: 7px 12px 7px 10px; }
          .hero h1 { margin-top: 21px; font-size: clamp(2.5rem, 12vw, 3.35rem); }
          .hero-lead { margin-top: 20px; }
          .hero-actions { margin-top: 27px; }
          .hero-actions .btn { flex: 1 1 auto; }
          .hero-note { font-size: 11.5px; }
          .map-card { padding: 10px; border-radius: 23px; }
          .map-top { flex-wrap: wrap; gap: 6px 8px; padding: 2px 3px 10px; font-size: 11px; }
          .map-window { gap: 8px; }
          .map-tabs { padding: 2px; font-size: 10px; margin-left: auto; }
          .map-tabs label { padding: 4px 8px; }
          .doc-panel, .rp-panel { padding: 11px; gap: 7px; border-radius: 15px; }
          .doc-list { gap: 6px; }
          .doc-row { grid-template-columns: 28px minmax(0, 1fr) auto; gap: 8px; padding: 7px 9px; border-radius: 11px; }
          .doc-ext { width: 28px; height: 28px; border-radius: 8px; font-size: 7.5px; }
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
          .doc-quote { padding: 7px 9px; font-size: 10px; border-radius: 11px; }
          .rp-facts { gap: 5px; }
          .rp-fact { padding: 6px 7px; font-size: 10px; border-radius: 10px; }
          .rp-fact small { font-size: 7.5px; margin-bottom: 3px; }
          .map-canvas { border-radius: 15px; }
          .map-label { padding: 5px 8px; font-size: 9.5px; gap: 5px; }
          .map-label i { width: 6px; height: 6px; }
          .map-label.parcel { top: 5%; left: 3%; }
          .map-label.zone { top: 15%; right: 3%; }
          .map-label.hit { top: 41%; left: 50%; }
          .map-foot { padding: 11px 3px 2px; font-size: 10.5px; }
          .map-coords { display: none; }
          .float-card { margin-top: 10px; }
          .h2 { font-size: clamp(1.92rem, 8.6vw, 2.5rem); }
          .section-head { margin-bottom: 28px; }
          .visual-stage { aspect-ratio: 16 / 9.5; }
          .visual-card h3 { font-size: 21px; }
          .mini-doc, .mini-report { inset: 12px; }
          .footer-grid { grid-template-columns: minmax(0, 1fr); gap: 30px; }
          .footer-brand { grid-column: auto; }
          .node-id { padding: 18px; }
          .did { font-size: 11.5px; }
          .footer-bottom { align-items: flex-start; flex-direction: column; }
        }
        @media (prefers-reduced-motion: reduce) {
          html { scroll-behavior: auto; }
          *, *::before, *::after { animation: none !important; transition-duration: .01ms !important; }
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
              <span class="brand-mark" aria-hidden="true">◎</span>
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
              <a class="btn btn-primary btn-sm" href="https://app.geocontext.ru/" aria-label="Войти в кабинет">Кабинет
                <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
              </a>
            </div>
          </div>
        </header>

        <main id="content">
          <section class="hero" id="top" aria-labelledby="hero-title">
            <div class="hero-bg" aria-hidden="true"><i class="orb orb-1"></i><i class="orb orb-2"></i></div>
            <svg class="hero-contours" viewBox="0 0 1440 860" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
              <g fill="none" stroke="#c7e8d9" stroke-width="1.1">
                <path d="M-120 170C140 30 370 260 610 116 840-22 1010 250 1250 112c104-60 220-34 320-92" opacity=".17"/>
                <path d="M-130 248C130 112 350 340 600 198 830 68 990 348 1240 204c112-64 230-20 330-80" opacity=".12"/>
                <path d="M-120 330C120 200 340 420 590 280 820 150 980 440 1230 296c120-70 230-30 330-90" opacity=".09"/>
                <path d="M-120 670C170 560 390 760 650 640 890 528 1060 770 1300 640c90-50 180-20 270-70" opacity=".12"/>
                <path d="M-120 760C170 650 390 850 650 730 890 618 1060 860 1300 730c90-50 180-20 270-70" opacity=".08"/>
              </g>
              <g fill="none" stroke="#c9ee6f" stroke-width="1.1" opacity=".16">
                <ellipse cx="1140" cy="170" rx="260" ry="128" transform="rotate(-12 1140 170)"/>
                <ellipse cx="1148" cy="190" rx="190" ry="88" transform="rotate(-12 1148 190)"/>
                <ellipse cx="1154" cy="206" rx="118" ry="50" transform="rotate(-12 1154 206)"/>
              </g>
              <g fill="#c9ee6f" opacity=".22">
                <circle cx="152" cy="152" r="2.2"/><circle cx="1430" cy="452" r="2.2"/><circle cx="86" cy="610" r="2"/><circle cx="742" cy="40" r="1.8"/>
              </g>
            </svg>

            <div class="wrap hero-grid">
              <div class="hero-copy">
                <p class="hero-pill"><span class="dot" aria-hidden="true"></span>Открытый проект · MIT · 0.3.0-alpha.1</p>
                <h1 id="hero-title">Карта и документы —<br><em>проверяемый вывод</em></h1>
                <p class="hero-lead">Исследование объекта: геометрия на карте, цитаты из действующих редакций и отчёт с основаниями.</p>
                <div class="hero-actions">
                  <a class="btn btn-primary" href="https://app.geocontext.ru/">Открыть кабинет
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
                      <desc id="map-desc">Демонстрационная карта: контур участка 47:14:1203001 пересекает зону 03. Область пересечения выделена жёлтой штриховкой.</desc>
                      <defs>
                        <linearGradient id="terrain" x1="0" y1="0" x2="1" y2="1">
                          <stop offset="0" stop-color="#0e342c"/><stop offset="1" stop-color="#08231d"/>
                        </linearGradient>
                        <pattern id="grid" width="40" height="40" patternUnits="userSpaceOnUse">
                          <path d="M40 0H0V40" fill="none" stroke="#d3ebdf" stroke-opacity=".06"/>
                        </pattern>
                        <pattern id="hatch" width="9" height="9" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
                          <line x1="0" y1="0" x2="0" y2="9" stroke="#ffe5a3" stroke-width="2.6" stroke-opacity=".62"/>
                        </pattern>
                        <clipPath id="parcel-clip">
                          <polygon points="126,134 322,98 388,226 338,374 160,388 102,252"/>
                        </clipPath>
                      </defs>
                      <rect width="640" height="508" fill="url(#terrain)"/>
                      <rect width="640" height="508" fill="url(#grid)"/>
                      <g fill="none" stroke="#8fc3ab" stroke-width="1" opacity=".11">
                        <path d="M-20 74C84 28 154 72 234 44s132-10 184 24"/>
                        <path d="M-20 108C88 62 158 104 238 78s130-8 180 24"/>
                        <path d="M-20 142C92 98 160 138 244 112s124-8 176 22"/>
                        <path d="M430 470c48-46 116-28 148-72s70-62 104-58"/>
                        <path d="M426 506c50-46 114-30 148-74s72-64 104-60"/>
                      </g>
                      <g fill="#5ba58c" fill-opacity=".07" stroke="#8ec5ad" stroke-opacity=".1">
                        <path d="M22 196 88 178l22 48-70 26z"/>
                        <path d="M24 278l62-18 24 50-70 24z"/>
                        <path d="M36 368l66-22 24 50-74 26z"/>
                        <path d="M446 64l78-10 12 56-84 12z"/>
                        <path d="M512 346l84-38 24 54-82 44z"/>
                      </g>
                      <g fill="none" stroke="#b6d8c9" stroke-linecap="round">
                        <path d="M-10 430C88 392 136 332 198 330s112-42 154-102 96-116 176-124 104 6 148-20" stroke-opacity=".12" stroke-width="8"/>
                        <path d="M-10 430C88 392 136 332 198 330s112-42 154-102 96-116 176-124 104 6 148-20" stroke-opacity=".3" stroke-width="1.4"/>
                        <path d="M436 520c-14-82 34-128 84-172s60-112 36-196 12-128 74-176" stroke-opacity=".1" stroke-width="7"/>
                        <path d="M436 520c-14-82 34-128 84-172s60-112 36-196 12-128 74-176" stroke-opacity=".25" stroke-width="1.3"/>
                      </g>
                      <path d="M660 20c-70 40-104 76-98 124s-26 80-76 106-12 82-48 114-46 82-48 150" fill="none" stroke="#15524b" stroke-width="24" stroke-linecap="round"/>
                      <path d="M660 20c-70 40-104 76-98 124s-26 80-76 106-12 82-48 114-46 82-48 150" fill="none" stroke="#4aa396" stroke-opacity=".38" stroke-width="1.5" stroke-linecap="round"/>
                      <polygon points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="#ffbe63" fill-opacity=".11"/>
                      <polygon points="126,134 322,98 388,226 338,374 160,388 102,252" fill="#c9ee6f" fill-opacity=".12"/>
                      <g clip-path="url(#parcel-clip)">
                        <polygon points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="#ffd56e" fill-opacity=".44"/>
                        <polygon points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="url(#hatch)"/>
                      </g>
                      <polygon class="zone-flow" points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="none" stroke="#ffc56f" stroke-width="2" stroke-dasharray="7 6" stroke-linejoin="round"/>
                      <polygon points="126,134 322,98 388,226 338,374 160,388 102,252" fill="none" stroke="#d7f785" stroke-width="2.6" stroke-linejoin="round"/>
                      <g fill="#0c3028" stroke="#d7f785" stroke-width="2">
                        <circle cx="126" cy="134" r="4.2"/><circle cx="322" cy="98" r="4.2"/><circle cx="388" cy="226" r="4.2"/><circle cx="338" cy="374" r="4.2"/><circle cx="160" cy="388" r="4.2"/><circle cx="102" cy="252" r="4.2"/>
                      </g>
                      <circle class="map-ping" cx="348" cy="236" r="23" fill="#ffe08a" opacity=".38"/>
                      <circle class="map-ping-2" cx="348" cy="236" r="16" fill="none" stroke="#ffe08a" stroke-width="1.4" opacity=".7"/>
                      <circle class="map-ping-3" cx="348" cy="236" r="16" fill="none" stroke="#c8f23f" stroke-width="1.3" opacity=".6"/>
                      <circle cx="348" cy="236" r="15" fill="#ffe08a" fill-opacity=".16" stroke="#ffe08a" stroke-opacity=".5" stroke-width="1.2"/>
                      <circle cx="348" cy="236" r="5.5" fill="#ffe08a" stroke="#0b2b24" stroke-width="2.2"/>
                      <g transform="translate(28 466)" fill="none" stroke="#c4dccf" stroke-linecap="round">
                        <path d="M0 0v7m0-3.5h64m0-3.5v7M32-2.5V2.5M64-2.5V2.5" stroke-width="1.4" opacity=".65"/>
                        <text x="0" y="24" fill="#9ab9ab" stroke="none" font-family="Segoe UI, sans-serif" font-size="10.5" letter-spacing=".4">0</text>
                        <text x="28" y="24" fill="#9ab9ab" stroke="none" font-family="Segoe UI, sans-serif" font-size="10.5" letter-spacing=".4">250</text>
                        <text x="58" y="24" fill="#9ab9ab" stroke="none" font-family="Segoe UI, sans-serif" font-size="10.5" letter-spacing=".4">500 м</text>
                      </g>
                      <g transform="translate(592 456)">
                        <circle r="21" fill="#08251f" fill-opacity=".78" stroke="#c4dccf" stroke-opacity=".3"/>
                        <path d="M0-12 5 3 0 0-5 3Z" fill="#c9ee6f"/>
                        <text x="0" y="-15" text-anchor="middle" fill="#dcebe3" font-family="Segoe UI, sans-serif" font-size="9.5" font-weight="600">С</text>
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
                          <path d="M28 0H0V28" fill="none" stroke="#d3ebdf" stroke-opacity=".07"/>
                        </pattern>
                        <pattern id="mini-hatch" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)">
                          <line x1="0" y1="0" x2="0" y2="8" stroke="#ffe5a3" stroke-width="2.4" stroke-opacity=".62"/>
                        </pattern>
                        <clipPath id="mini-parcel-clip">
                          <polygon points="62,70 188,48 236,118 204,200 92,214 50,142"/>
                        </clipPath>
                      </defs>
                      <rect width="400" height="250" fill="url(#mini-grid)"/>
                      <polygon points="176,26 356,48 366,160 274,224 190,186 214,120 158,82" fill="#ffbe63" fill-opacity=".12"/>
                      <polygon points="62,70 188,48 236,118 204,200 92,214 50,142" fill="#c9ee6f" fill-opacity=".14"/>
                      <g clip-path="url(#mini-parcel-clip)">
                        <polygon points="176,26 356,48 366,160 274,224 190,186 214,120 158,82" fill="#ffd56e" fill-opacity=".46"/>
                        <polygon points="176,26 356,48 366,160 274,224 190,186 214,120 158,82" fill="url(#mini-hatch)"/>
                      </g>
                      <polygon class="mini-zone" points="176,26 356,48 366,160 274,224 190,186 214,120 158,82" fill="none" stroke="#ffc56f" stroke-width="2" stroke-linejoin="round"/>
                      <polygon points="62,70 188,48 236,118 204,200 92,214 50,142" fill="none" stroke="#d7f785" stroke-width="2.4" stroke-linejoin="round"/>
                      <circle class="mini-ping" cx="212" cy="128" r="20" fill="#ffe08a" opacity=".4"/>
                      <circle cx="212" cy="128" r="16" fill="#ffe08a" fill-opacity=".16" stroke="#ffe08a" stroke-opacity=".5"/>
                      <circle cx="212" cy="128" r="5.5" fill="#ffe08a" stroke="#0b2b24" stroke-width="2.2"/>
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
                  <span class="brand-mark" aria-hidden="true">◎</span>
                  <span class="brand-text">Геоконтекст<small>от Cybercore</small></span>
                </a>
                <p>Карта, документы и проверяемый вывод. Открытый код, данные на вашем узле.</p>
              </div>
              <div>
                <p class="footer-title">Продукт</p>
                <ul class="footer-links">
                  <li><a href="https://app.geocontext.ru/">Кабинет</a></li>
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
