using System.Net;

namespace GeoContext;

/// <summary>Публичная витрина узла: рассказывает о продукте и показывает идентификатор сервиса без входа и рабочих разделов.</summary>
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
        <title>Геоконтекст — что означает расположение объекта?</title>
        <meta name="description" content="Геоконтекст — открытый проект для исследования пространственных связей и их значения по документам и картам: локальный RAG с цитатами, исследования, отчёты и вход через агента Cybercore.">
        <meta name="theme-color" content="#041a15">
        <meta name="color-scheme" content="light dark">
        <link rel="canonical" href="https://geocontext.ru/">
        <link rel="icon" href="data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 36 36'%3E%3Crect width='36' height='36' rx='10' fill='%23073a2e'/%3E%3Cpath d='M7 24.5c4.5-8.5 11.5-12 22-10M8 18.5c4.8-7.3 12.2-10.3 20-8M11 29c5.5-5.4 11.2-6.8 18.5-5.2' fill='none' stroke='%23c9ee6f' stroke-width='2' stroke-linecap='round'/%3E%3Ccircle cx='16.5' cy='16.5' r='3.6' fill='%23c9ee6f'/%3E%3C/svg%3E">
        <meta property="og:type" content="website">
        <meta property="og:site_name" content="Геоконтекст">
        <meta property="og:locale" content="ru_RU">
        <meta property="og:title" content="Геоконтекст — что означает расположение объекта?">
        <meta property="og:description" content="Связываем геометрию места с документами, нормами и выводами — чтобы решение можно было проверить.">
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
          --brand-2: #12a67c;
          --brand-soft: rgba(10, 122, 92, .09);
          --accent: #c8f23f;
          --accent-soft: rgba(200, 242, 63, .18);
          --accent-ink: #092117;
          --amber: #b06a10;
          --amber-soft: rgba(176, 106, 16, .11);
          --coral: #bf5235;
          --coral-soft: rgba(191, 82, 53, .11);
          --focus: #0a7a5c;
          --grad-text: linear-gradient(118deg, #0a7a5c 0%, #0e9f78 48%, #52b34a 100%);
          --grad-brand: linear-gradient(135deg, #0a7a5c 0%, #14ab80 100%);
          --shadow-sm: 0 1px 2px rgba(8, 28, 23, .05), 0 10px 26px -16px rgba(8, 28, 23, .22);
          --shadow: 0 1px 0 rgba(255, 255, 255, .8) inset, 0 34px 70px -34px rgba(8, 44, 34, .32);
          --hero-bg: #041a15;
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
            --brand-2: #9bf07a;
            --brand-soft: rgba(103, 224, 178, .12);
            --accent-soft: rgba(200, 242, 63, .12);
            --amber: #f2bd67;
            --amber-soft: rgba(242, 189, 103, .12);
            --coral: #ff9c7d;
            --coral-soft: rgba(255, 156, 125, .12);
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
          --brand-2: #9bf07a;
          --brand-soft: rgba(103, 224, 178, .12);
          --accent-soft: rgba(200, 242, 63, .12);
          --amber: #f2bd67;
          --amber-soft: rgba(242, 189, 103, .12);
          --coral: #ff9c7d;
          --coral-soft: rgba(255, 156, 125, .12);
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
        h1, h2, h3, p, figure, blockquote, ol, ul { margin: 0; }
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
        .brand-mark { width: 34px; height: 34px; color: var(--accent); }
        .brand-text { display: grid; line-height: 1.1; font-weight: 700; font-size: 16.5px; letter-spacing: -.01em; }
        .brand-text small { margin-top: 4px; color: var(--hero-muted); font-size: 9.5px; font-weight: 600; letter-spacing: .2em; text-transform: uppercase; }
        .nav { display: flex; align-items: center; gap: 2px; margin-left: auto; }
        .nav a {
          padding: 9px 13px; border-radius: 999px; white-space: nowrap;
          color: var(--hero-muted); font-size: 13.5px; font-weight: 550; text-decoration: none;
          transition: color .2s, background .2s;
        }
        .nav a:hover { color: var(--hero-ink); background: rgba(255, 255, 255, .08); }
        .header-actions { display: flex; align-items: center; gap: 8px; flex: none; }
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
        .header-github {
          display: inline-flex; align-items: center; gap: 7px; padding: 9px 12px; border-radius: 999px;
          color: var(--hero-muted); font-size: 13.5px; font-weight: 550; text-decoration: none;
          transition: color .2s, background .2s;
        }
        .header-github:hover { color: var(--hero-ink); background: rgba(255, 255, 255, .08); }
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
        .btn-sm .short { display: none; }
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
        .hero-grid { display: grid; grid-template-columns: minmax(0, 1.04fr) minmax(0, .96fr); gap: 62px; align-items: center; }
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
        .hero-lead { margin-top: 25px; max-width: 540px; color: var(--hero-muted); font-size: clamp(1.02rem, 1.3vw, 1.17rem); line-height: 1.66; }
        .hero-actions { display: flex; flex-wrap: wrap; gap: 12px; margin-top: 34px; }
        .hero-note { display: flex; flex-wrap: wrap; gap: 8px 22px; margin-top: 24px; color: #9eb8ac; font-size: 13px; }
        .hero-note span { display: inline-flex; align-items: center; gap: 8px; }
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
        }
        .float-tag { display: inline-flex; align-items: center; gap: 6px; padding: 4px 10px; border-radius: 999px; background: #e2efe7; color: #0a6149; font-size: 10px; font-weight: 700; letter-spacing: .09em; text-transform: uppercase; }
        .float-card p { margin: 10px 0 9px; font: 600 16.5px/1.36 var(--sans); letter-spacing: -.022em; }
        .float-card small { display: block; color: #5b6d65; font-size: 11.5px; line-height: 1.45; }
        .float-card small b { color: #0a6149; font-weight: 650; }
        .float-card { animation: floaty 6.5s ease-in-out infinite; }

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
        .mini-chip.muted { background: rgba(255, 255, 255, .06); color: #b8d0c5; }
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

        /* Trust bar */
        .trust-wrap { position: relative; z-index: 5; margin-top: -60px; }
        .trust-bar {
          display: grid; grid-template-columns: repeat(4, minmax(0, 1fr)); padding: 8px;
          border-radius: 28px; background: var(--card); color: var(--ink);
          border: 1px solid var(--line); box-shadow: var(--shadow);
        }
        .trust-item { display: flex; align-items: center; gap: 14px; padding: 15px 18px; border-left: 1px solid var(--line); min-width: 0; border-radius: 20px; transition: background .25s ease; }
        .trust-item:hover { background: var(--surface); }
        .trust-item:first-child { border-left: 0; }
        .trust-icon {
          display: grid; place-items: center; width: 46px; height: 46px; border-radius: 15px; flex: none;
          background: linear-gradient(145deg, #03241c 0%, #074b3a 58%, #0a634d 100%);
          color: #c8f23f;
          box-shadow: 0 10px 20px -12px rgba(4, 48, 37, .85), inset 0 1px 0 rgba(255, 255, 255, .16);
          transition: transform .35s cubic-bezier(.2, .8, .2, 1), box-shadow .35s ease;
        }
        .trust-icon svg { width: 24px; height: 24px; stroke-width: 2.3; }
        .trust-item:hover .trust-icon { transform: translateY(-3px) rotate(-5deg) scale(1.05); box-shadow: 0 16px 26px -12px rgba(8, 102, 78, .8), inset 0 1px 0 rgba(255, 255, 255, .32); }
        .trust-item b { display: block; font-size: 14px; font-weight: 700; line-height: 1.28; }
        .trust-item span { display: block; margin-top: 2px; color: var(--muted); font-size: 12px; line-height: 1.38; }

        /* Sections */
        .section { padding: 116px 0; }
        .section-head { max-width: 780px; margin-bottom: 52px; }
        .section-head.center { margin-inline: auto; text-align: center; }
        .eyebrow {
          display: inline-flex; align-items: center; gap: 9px; margin-bottom: 20px; padding: 7px 14px 7px 11px;
          border-radius: 999px; background: var(--brand-soft); color: var(--brand);
          font-size: 11px; font-weight: 700; letter-spacing: .14em; line-height: 1.2; text-transform: uppercase;
        }
        .eyebrow::before { content: ""; width: 6px; height: 6px; border-radius: 50%; background: currentColor; box-shadow: 0 0 0 3px var(--accent-soft); }
        .h2 { font-size: clamp(2.05rem, 3.9vw, 3.45rem); line-height: 1.05; letter-spacing: -.042em; }
        .h2 em {
          font-style: normal; color: var(--brand);
          background: var(--grad-text); -webkit-background-clip: text; background-clip: text; -webkit-text-fill-color: transparent;
        }
        .section-lead { margin-top: 22px; max-width: 680px; color: var(--muted); font-size: clamp(1.01rem, 1.25vw, 1.14rem); line-height: 1.68; }
        .section-head.center .section-lead { margin-inline: auto; }
        .on-dark { color: var(--hero-ink); }
        .on-dark .eyebrow { color: var(--accent); background: rgba(200, 242, 63, .1); }
        .on-dark .eyebrow::before { box-shadow: 0 0 0 3px rgba(200, 242, 63, .18); }
        .on-dark .h2 em { background: linear-gradient(100deg, #d9ff7a, #86f2c2); -webkit-background-clip: text; background-clip: text; -webkit-text-fill-color: transparent; }
        .on-dark .section-lead { color: var(--hero-muted); }

        /* About */
        .about { padding-top: 128px; }
        .about-grid { display: grid; grid-template-columns: 1.06fr .94fr; gap: 64px; align-items: end; margin-bottom: 56px; }
        .about-text p + p { margin-top: 16px; color: var(--ink-soft); font-size: 15.5px; line-height: 1.68; }
        .about-text .section-lead { margin-top: 0; }
        .layers { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 18px; }
        .layer {
          position: relative; display: flex; flex-direction: column; min-height: 292px; padding: 28px;
          border-radius: 26px; background: linear-gradient(180deg, var(--card) 0%, var(--card-2) 100%);
          border: 1px solid var(--line); overflow: hidden;
          transition: transform .25s ease, box-shadow .25s ease, border-color .25s ease;
        }
        .layer:hover { transform: translateY(-6px); box-shadow: var(--shadow); border-color: var(--line-strong); }
        .layer-top { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin-bottom: 28px; }
        .layer-icon {
          display: grid; place-items: center; width: 48px; height: 48px; border-radius: 15px;
          color: var(--layer-color, var(--brand)); background: var(--layer-bg, var(--brand-soft));
          border: 1px solid color-mix(in srgb, var(--layer-color, var(--brand)) 22%, transparent);
          transition: transform .35s cubic-bezier(.2, .8, .2, 1), background .25s ease;
        }
        .layer-icon svg { width: 24px; height: 24px; stroke-width: 2; }
        .layer:hover .layer-icon { transform: translateY(-2px) rotate(-6deg) scale(1.06); }
        .layer-num { padding: 6px 10px; border-radius: 999px; background: var(--surface); border: 1px solid var(--line); color: var(--muted); font: 600 11px/1 var(--mono); letter-spacing: .06em; transition: color .25s ease, border-color .25s ease; }
        .layer:hover .layer-num { color: var(--layer-color, var(--brand)); border-color: color-mix(in srgb, var(--layer-color, var(--brand)) 35%, transparent); }
        .layer h3 { font-size: 27px; margin-bottom: 10px; }
        .layer p { color: var(--muted); font-size: 14.5px; line-height: 1.64; }
        .layer-tags { display: flex; flex-wrap: wrap; gap: 7px; margin-top: auto; padding-top: 22px; }
        .layer-1 { --layer-color: var(--brand); --layer-bg: var(--brand-soft); }
        .layer-2 { --layer-color: var(--amber); --layer-bg: var(--amber-soft); }
        .layer-3 { --layer-color: var(--coral); --layer-bg: var(--coral-soft); }

        /* How */
        .how { background: var(--surface); border-top: 1px solid var(--line); border-bottom: 1px solid var(--line); }
        .how-grid { display: grid; grid-template-columns: minmax(0, 1.02fr) minmax(0, .98fr); gap: 72px; align-items: start; }
        .steps { list-style: none; padding: 0; margin-top: 40px; }
        .steps li { position: relative; display: grid; grid-template-columns: 46px minmax(0, 1fr); gap: 18px; padding-bottom: 27px; }
        .steps li:last-child { padding-bottom: 0; }
        .steps li:not(:last-child)::before { content: ""; position: absolute; left: 22px; top: 50px; bottom: 2px; width: 2px; border-radius: 2px; background: linear-gradient(var(--line-strong), var(--line)); }
        .step-num {
          position: relative; z-index: 1; display: grid; place-items: center; width: 46px; height: 46px; border-radius: 15px;
          background: var(--grad-brand); color: #fff; border: 1px solid rgba(255, 255, 255, .2);
          font: 700 12.5px/1 var(--mono); letter-spacing: .04em;
          box-shadow: 0 12px 24px -12px rgba(10, 122, 92, .7);
        }
        .steps h3 { margin: 6px 0 7px; font-size: 23px; letter-spacing: -.026em; transition: color .2s ease; }
        .steps p { max-width: 475px; color: var(--muted); font-size: 14.5px; line-height: 1.64; }
        .steps li:hover h3 { color: var(--brand); }
        .step-num::after { content: ""; position: absolute; inset: -4px; border-radius: 19px; border: 1.5px solid var(--brand); opacity: 0; animation: stepRing 3.8s ease-out infinite; }
        .steps li:nth-child(2) .step-num::after { animation-delay: .5s; }
        .steps li:nth-child(3) .step-num::after { animation-delay: 1s; }
        .steps li:nth-child(4) .step-num::after { animation-delay: 1.5s; }
        .report-wrap { position: relative; z-index: 0; }
        .report-card {
          position: relative; padding: 26px; border-radius: 26px; background: var(--card);
          border: 1px solid var(--line); box-shadow: var(--shadow);
        }
        .report-card::before { content: ""; position: absolute; z-index: -1; inset: 16px -14px -14px 16px; border-radius: 26px; background: var(--card); border: 1px solid var(--line); opacity: .7; }
        .report-meta { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 10px; margin-bottom: 23px; padding-bottom: 16px; border-bottom: 1px solid var(--line); }
        .report-meta .map-window { color: var(--muted); font-size: 11.5px; }
        .report-meta .map-dots i { background: var(--line-strong); }
        .report-meta .map-dots i:first-child { background: var(--coral); }
        .chip { display: inline-flex; align-items: center; gap: 6px; padding: 6px 11px; border-radius: 999px; font-size: 11px; font-weight: 650; line-height: 1.2; letter-spacing: .04em; white-space: nowrap; }
        .chip-green { color: var(--brand); background: var(--brand-soft); }
        .chip-amber { color: var(--amber); background: var(--amber-soft); }
        .chip-plain { color: var(--muted); background: var(--surface); border: 1px solid var(--line); }
        .report-state { display: inline-flex; align-items: center; gap: 7px; color: var(--brand); font-size: 12px; font-weight: 650; }
        .report-state i { width: 7px; height: 7px; border-radius: 50%; background: var(--brand); box-shadow: 0 0 0 3px var(--brand-soft); }
        .label { display: block; margin-bottom: 7px; color: var(--muted); font-size: 10.5px; font-weight: 700; letter-spacing: .14em; text-transform: uppercase; }
        .report-card h3 { font-size: 26px; line-height: 1.15; letter-spacing: -.026em; }
        .answer { margin-top: 21px; padding: 17px 18px 18px; border-radius: 18px; background: var(--surface); border: 1px solid var(--line); }
        .answer .label { color: var(--brand); }
        .answer p { color: var(--ink-soft); font-size: 14.5px; line-height: 1.62; }
        .cites { margin-top: 20px; }
        .cite { display: flex; align-items: flex-start; gap: 12px; padding: 11px 0; border-top: 1px solid var(--line); }
        .cite:first-of-type { border-top: 0; }
        .cite-num { display: grid; place-items: center; width: 25px; height: 25px; border-radius: 8px; flex: none; background: var(--brand-soft); color: var(--brand); font: 650 11px/1 var(--mono); }
        .cite b { display: block; font-size: 13.5px; font-weight: 650; line-height: 1.35; }
        .cite span { display: block; margin-top: 2px; color: var(--muted); font-size: 12px; line-height: 1.4; }
        .report-foot { display: flex; align-items: center; justify-content: space-between; flex-wrap: wrap; gap: 8px; margin-top: 18px; padding-top: 16px; border-top: 1px dashed var(--line-strong); color: var(--muted); font-size: 11.5px; }

        /* Features bento */
        .features-grid { display: grid; grid-template-columns: repeat(12, minmax(0, 1fr)); gap: 18px; }
        .feature {
          position: relative; display: flex; flex-direction: column; grid-column: span 4; min-height: 280px; padding: 28px;
          border-radius: 26px; background: linear-gradient(180deg, var(--card) 0%, var(--card-2) 100%);
          border: 1px solid var(--line); overflow: hidden;
          transition: transform .25s ease, box-shadow .25s ease, border-color .25s ease;
        }
        .feature:hover { transform: translateY(-6px); box-shadow: var(--shadow); border-color: var(--line-strong); }
        .span-7 { grid-column: span 7; }
        .span-5 { grid-column: span 5; }
        .span-6 { grid-column: span 6; }
        .feature-icon {
          position: relative; display: grid; place-items: center; width: 48px; height: 48px; margin-bottom: 22px; border-radius: 15px;
          background: var(--brand-soft); color: var(--brand); border: 1px solid color-mix(in srgb, var(--brand) 22%, transparent);
          transition: transform .35s cubic-bezier(.2, .8, .2, 1), background .25s ease;
        }
        .feature-icon svg { width: 24px; height: 24px; stroke-width: 2; }
        .feature-icon.amber { background: var(--amber-soft); color: var(--amber); border-color: color-mix(in srgb, var(--amber) 24%, transparent); }
        .feature-icon.coral { background: var(--coral-soft); color: var(--coral); border-color: color-mix(in srgb, var(--coral) 24%, transparent); }
        .feature:hover .feature-icon { transform: translateY(-2px) rotate(-6deg) scale(1.06); }
        .feature h3 { position: relative; margin-bottom: 9px; font-size: 25px; letter-spacing: -.028em; }
        .feature p { position: relative; color: var(--muted); font-size: 14.5px; line-height: 1.64; }
        .tags { position: relative; display: flex; flex-wrap: wrap; gap: 7px; margin-top: auto; padding-top: 22px; }
        .tag { display: inline-flex; align-items: center; padding: 5px 11px; border-radius: 999px; background: var(--surface); border: 1px solid var(--line); color: var(--ink-soft); font-size: 11.5px; font-weight: 600; line-height: 1.25; white-space: nowrap; }
        .flow { position: relative; display: flex; align-items: center; flex-wrap: wrap; gap: 6px; margin-top: 20px; }
        .flow span { display: inline-flex; align-items: center; min-height: 28px; padding: 0 11px; border-radius: 999px; background: var(--surface); border: 1px solid var(--line); color: var(--ink-soft); font: 600 11.5px/1 var(--sans); white-space: nowrap; }
        .flow span.key { color: var(--brand); border-color: transparent; background: linear-gradient(var(--card), var(--card)) padding-box, var(--grad-brand) border-box; border: 1px solid transparent; }
        .flow b { color: var(--muted); font-weight: 400; font-size: 12px; }
        .rag-sample { position: relative; margin-top: 21px; padding: 15px 16px; border-radius: 18px; background: radial-gradient(420px 160px at 100% 0%, rgba(200, 242, 63, .14), transparent 70%), linear-gradient(160deg, #08261f 0%, #051a15 100%); border: 1px solid rgba(215, 242, 230, .12); box-shadow: inset 0 1px 0 rgba(255, 255, 255, .06); }
        .tags-after-sample { margin-top: 0; padding-top: 18px; }
        .rag-query { display: flex; align-items: center; gap: 8px; color: #e6f3ec; font-size: 12.5px; font-weight: 550; }
        .rag-query svg { width: 15px; height: 15px; color: var(--accent); }
        .rag-bars { display: grid; gap: 6px; margin: 12px 0 11px; }
        .rag-bars i { display: block; height: 5px; border-radius: 99px; background: linear-gradient(90deg, rgba(134, 242, 194, .75) 0 64%, rgba(255, 255, 255, .08) 64%); animation: ragBar 3.4s cubic-bezier(.4, 0, .2, 1) infinite; }
        .rag-bars i:nth-child(2) { background: linear-gradient(90deg, rgba(200, 242, 63, .8) 0 86%, rgba(255, 255, 255, .08) 86%); animation-delay: .22s; }
        .rag-bars i:nth-child(3) { background: linear-gradient(90deg, rgba(134, 242, 194, .5) 0 48%, rgba(255, 255, 255, .08) 48%); animation-delay: .44s; }
        .flow span { animation: flowStep 3.2s ease-in-out infinite; }
        .flow span:nth-of-type(2) { animation-delay: .35s; }
        .flow span:nth-of-type(3) { animation-delay: .7s; }
        .flow span:nth-of-type(4) { animation-delay: 1.05s; }
        .rag-cite { display: flex; align-items: center; gap: 7px; color: #9db9ad; font-size: 11.5px; }
        .rag-cite b { display: grid; place-items: center; width: 18px; height: 18px; border-radius: 6px; background: rgba(200, 242, 63, .16); color: var(--accent); font: 650 10px/1 var(--mono); }

        /* Principles */
        .principles {
          position: relative; isolation: isolate; overflow: hidden; color: var(--hero-ink); --focus: var(--accent);
          background:
            radial-gradient(820px 520px at 92% 0%, rgba(200, 242, 63, .12), transparent 62%),
            radial-gradient(640px 480px at 0% 100%, rgba(34, 170, 130, .18), transparent 68%),
            linear-gradient(160deg, #041a15 0%, #072b22 56%, #03140f 100%);
        }
        .principles .section-head { max-width: 840px; }
        .principles-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 18px; }
        .principle { padding: 30px; border-radius: 24px; background: rgba(255, 255, 255, .045); border: 1px solid var(--hero-line); transition: background .25s ease, border-color .25s ease, transform .25s ease; }
        .principle:hover { background: rgba(255, 255, 255, .07); border-color: rgba(200, 242, 63, .28); transform: translateY(-3px); }
        .principle .num { display: inline-flex; align-items: center; padding: 6px 11px; border-radius: 999px; background: rgba(200, 242, 63, .1); color: var(--accent); font: 650 11.5px/1 var(--mono); letter-spacing: .06em; }
        .principle h3 { margin: 16px 0 9px; font-size: 28px; letter-spacing: -.028em; }
        .principle p { color: var(--hero-muted); font-size: 14.5px; line-height: 1.66; }
        .manifesto {
          display: grid; grid-template-columns: auto minmax(0, 1fr); gap: 26px; align-items: center;
          margin-top: 18px; padding: 34px 38px; border-radius: 24px;
          background: linear-gradient(120deg, rgba(200, 242, 63, .13), rgba(255, 255, 255, .035));
          border: 1px solid rgba(200, 242, 63, .25);
        }
        .manifesto-mark { font: 700 96px/.7 var(--display); color: var(--accent); opacity: .9; }
        .manifesto blockquote { font: 600 clamp(1.3rem, 2.2vw, 1.95rem)/1.28 var(--display); letter-spacing: -.026em; color: #f3f8f2; }
        .manifesto cite { display: block; margin-top: 12px; color: #a8c3b7; font: 500 12px/1.4 var(--sans); font-style: normal; letter-spacing: .06em; text-transform: uppercase; }

        /* Status */
        .status-grid { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 18px; }
        .status-col { position: relative; padding: 28px; border-radius: 26px; background: linear-gradient(180deg, var(--card) 0%, var(--card-2) 100%); border: 1px solid var(--line); }
        .status-col.status-now { border-color: transparent; background: linear-gradient(var(--card), var(--card-2)) padding-box, linear-gradient(150deg, var(--brand-2), var(--accent)) border-box; border: 1px solid transparent; box-shadow: var(--shadow-sm); }
        .status-head { display: flex; align-items: center; gap: 11px; margin-bottom: 20px; padding-bottom: 18px; border-bottom: 1px solid var(--line); }
        .status-dot { width: 10px; height: 10px; border-radius: 50%; flex: none; background: var(--dot, var(--brand)); box-shadow: 0 0 0 4px var(--dot-ring, var(--brand-soft)); }
        .status-now { --dot: var(--brand); --dot-ring: var(--brand-soft); }
        .status-next { --dot: var(--amber); --dot-ring: var(--amber-soft); }
        .status-later { --dot: #7d9188; --dot-ring: rgba(125, 145, 136, .16); }
        .status-head h3 { font-size: 25px; letter-spacing: -.026em; }
        .status-col ul { list-style: none; padding: 0; display: grid; gap: 13px; }
        .status-col li { position: relative; padding-left: 22px; color: var(--ink-soft); font-size: 14.5px; line-height: 1.55; }
        .status-col li::before { content: ""; position: absolute; left: 2px; top: .58em; width: 6px; height: 6px; border-radius: 50%; background: var(--dot, var(--brand)); }
        .status-later li::before { background: transparent; border: 1.5px solid #7d9188; }
        .status-now .status-dot, .status-next .status-dot { animation: pulse 2.8s ease-in-out infinite; }
        .status-next .status-dot { animation-delay: .6s; }
        .status-col { transition: transform .25s ease, box-shadow .25s ease; }
        .status-col:hover { transform: translateY(-4px); box-shadow: var(--shadow-sm); }
        .status-note { margin-top: 22px; color: var(--muted); font-size: 13px; }

        /* FAQ */
        .faq { padding-top: 12px; }
        .faq-grid { display: grid; grid-template-columns: .82fr 1.18fr; gap: 64px; align-items: start; }
        .faq-intro { position: sticky; top: 108px; }
        .faq-intro .section-lead { max-width: 420px; }
        .text-link { display: inline-flex; align-items: center; gap: 8px; margin-top: 26px; color: var(--brand); font-size: 14px; font-weight: 650; text-decoration: none; border-bottom: 1px solid currentColor; padding-bottom: 2px; }
        .text-link svg { width: 15px; height: 15px; transition: transform .2s ease; }
        .text-link:hover svg { transform: translate(2px, -2px); }
        .faq-list { display: grid; gap: 11px; }
        .faq-list details { border-radius: 20px; background: var(--card); border: 1px solid var(--line); transition: border-color .2s ease, box-shadow .2s ease; }
        .faq-list details[open] { border-color: var(--line-strong); box-shadow: var(--shadow-sm); }
        .faq-list summary { display: flex; align-items: center; justify-content: space-between; gap: 18px; padding: 19px 21px; cursor: pointer; list-style: none; font-size: 15.5px; font-weight: 650; line-height: 1.4; border-radius: 20px; transition: color .2s ease; }
        .faq-list summary:hover { color: var(--brand); }
        .faq-list summary::-webkit-details-marker { display: none; }
        .faq-list summary::after { content: "+"; display: grid; place-items: center; width: 28px; height: 28px; flex: none; border-radius: 50%; border: 1px solid var(--line-strong); color: var(--brand); font: 400 19px/1 var(--sans); transition: background .25s, transform .3s ease, color .25s; }
        .faq-list summary:hover::after { background: var(--brand-soft); transform: scale(1.08); }
        .faq-list details[open] summary::after { content: "−"; background: var(--brand-soft); transform: rotate(180deg); }
        .faq-body { padding: 0 21px 21px; max-width: 660px; color: var(--muted); font-size: 14.5px; line-height: 1.68; }
        @supports selector(::details-content) {
          .faq-list { interpolate-size: allow-keywords; }
          .faq-list details::details-content { block-size: 0; overflow: clip; opacity: 0; transition: block-size .4s cubic-bezier(.2, .7, .2, 1), opacity .3s ease, content-visibility .4s allow-discrete; }
          .faq-list details[open]::details-content { block-size: auto; opacity: 1; }
        }

        /* CTA */
        .cta { padding: 20px 0 108px; }
        .cta-card {
          position: relative; isolation: isolate; overflow: hidden; padding: 66px 64px; border-radius: 34px; color: var(--hero-ink); --focus: var(--accent);
          background:
            radial-gradient(600px 360px at 90% 10%, rgba(200, 242, 63, .24), transparent 66%),
            radial-gradient(480px 360px at 0% 100%, rgba(34, 170, 130, .3), transparent 68%),
            linear-gradient(135deg, #06382c 0%, #0a5a45 56%, #073327 100%);
          border: 1px solid rgba(255, 255, 255, .13);
          box-shadow: 0 44px 88px -38px rgba(7, 55, 43, .6);
        }
        .cta-contours { position: absolute; inset: 0; z-index: -1; width: 100%; height: 100%; pointer-events: none; }
        .cta-content { position: relative; max-width: 700px; }
        .cta-card .eyebrow { color: var(--accent); background: rgba(200, 242, 63, .1); }
        .cta-card .h2 { font-size: clamp(2.3rem, 4.5vw, 3.85rem); color: #f5f9f3; }
        .cta-card .h2 em { color: #c8f23f; background: linear-gradient(100deg, #d9ff7a, #86f2c2); -webkit-background-clip: text; background-clip: text; -webkit-text-fill-color: transparent; }
        .cta-card p { margin-top: 20px; max-width: 560px; color: #c2d6cc; font-size: 16px; line-height: 1.66; }
        .cta-card .hero-actions { margin-top: 30px; }
        .cta-note { display: flex; align-items: center; gap: 8px; margin-top: 20px; color: #a6c1b5; font-size: 12.5px; }
        .cta-note svg { width: 15px; height: 15px; color: var(--accent); }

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
        @keyframes ragBar { 0% { clip-path: inset(0 100% 0 0); } 45%, 72% { clip-path: inset(0 0 0 0); } 100% { clip-path: inset(0 100% 0 0); } }
        @keyframes flowStep { 0%, 100% { transform: translateY(0); } 14%, 30% { transform: translateY(-3px); } }
        @keyframes stepRing { 0% { opacity: .7; transform: scale(1); } 70%, 100% { opacity: 0; transform: scale(1.22); } }
        .map-ping { transform-origin: 348px 236px; animation: ping 3.2s ease-out infinite; }
        @supports (animation-timeline: view()) {
          @media (prefers-reduced-motion: no-preference) {
            .reveal { animation: rise linear both; animation-timeline: view(); animation-range: entry 0% cover 24%; }
            .layers .layer:nth-child(2), .features-grid .feature:nth-child(2), .principles-grid .principle:nth-child(2), .status-grid .status-col:nth-child(2) { animation-range: entry 5% cover 29%; }
            .layers .layer:nth-child(3), .features-grid .feature:nth-child(3), .principles-grid .principle:nth-child(3), .status-grid .status-col:nth-child(3) { animation-range: entry 10% cover 34%; }
            .features-grid .feature:nth-child(4) { animation-range: entry 7% cover 31%; }
            .features-grid .feature:nth-child(5) { animation-range: entry 12% cover 35%; }
            .features-grid .feature:nth-child(6) { animation-range: entry 17% cover 39%; }
            .principles-grid .principle:nth-child(4) { animation-range: entry 15% cover 37%; }
            .steps li:nth-child(2) { animation-range: entry 3% cover 27%; }
            .steps li:nth-child(3) { animation-range: entry 6% cover 30%; }
            .steps li:nth-child(4) { animation-range: entry 9% cover 33%; }
          }
        }

        /* Responsive */
        .nowrap { white-space: nowrap; }
        @media (max-width: 1100px) {
          .nav { display: none; }
          .header-actions { margin-left: auto; }
          .hero { padding-top: 132px; }
          .hero-grid { grid-template-columns: minmax(0, 1fr); gap: 52px; }
          .hero-copy { max-width: 700px; }
          .hero h1 { font-size: clamp(2.9rem, 8.2vw, 5rem); }
          .hero-visual { width: min(100%, 620px); margin-inline: auto; }
          .float-card { right: 8px; bottom: 58px; }
        }
        @media (max-width: 1080px) {
          .trust-item { padding-inline: 14px; }
          .how-grid, .faq-grid { gap: 46px; }
          .about-grid { gap: 44px; }
        }
        @media (max-width: 980px) {
          .trust-bar { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .trust-item:nth-child(odd) { border-left: 0; }
          .trust-item:nth-child(n+3) { border-top: 1px solid var(--line); }
          .about-grid { grid-template-columns: minmax(0, 1fr); align-items: start; gap: 26px; }
          .about-text .section-lead { max-width: 720px; }
          .layers { grid-template-columns: minmax(0, 1fr); }
          .layer { min-height: 0; }
          .layer-top { margin-bottom: 22px; }
          .how-grid { grid-template-columns: minmax(0, 1fr); gap: 48px; }
          .report-wrap { width: min(100%, 620px); margin-inline: auto; }
          .features-grid { grid-template-columns: repeat(2, minmax(0, 1fr)); }
          .feature, .span-7, .span-5, .span-6 { grid-column: span 1; }
          .status-grid { grid-template-columns: minmax(0, 1fr); }
          .faq-grid { grid-template-columns: minmax(0, 1fr); gap: 34px; }
          .faq-intro { position: static; }
          .faq-intro .section-lead { max-width: 640px; }
          .footer-grid { grid-template-columns: 1fr 1fr; }
          .footer-brand { grid-column: 1 / -1; }
        }
        @media (max-width: 720px) {
          .section { padding: 84px 0; }
          .about { padding-top: 120px; }
          .cta { padding-bottom: 80px; }
          .cta-card { padding: 44px 28px; border-radius: 28px; }
          .manifesto { grid-template-columns: minmax(0, 1fr); gap: 10px; padding: 28px 26px; }
          .manifesto-mark { font-size: 64px; height: 34px; }
          .float-card { position: relative; right: auto; bottom: auto; width: auto; margin: 12px 2px 2px; transform: none; }
          .cta-contours { display: none; }
          .flow { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 7px; }
          .flow b { display: none; }
          .flow span { justify-content: center; }
          .features-grid { grid-template-columns: minmax(0, 1fr); }
          .feature { min-height: 0; }
          .report-card { padding: 23px; }
          .report-card::before { inset: 12px -9px -10px 12px; }
          .principles-grid { grid-template-columns: minmax(0, 1fr); }
          .trust-wrap { margin-top: -46px; }
        }
        @media (max-width: 560px) {
          .wrap { width: min(100% - 28px, var(--wrap)); }
          .site-header { top: 8px; margin-top: 8px; }
          .header-inner { min-height: 54px; gap: 8px; padding: 5px 5px 5px 12px; }
          .header-actions { gap: 6px; }
          .header-github { display: none; }
          .brand { gap: 8px; }
          .brand-mark { width: 29px; height: 29px; }
          .brand-text { font-size: 14.5px; }
          .brand-text small { font-size: 8px; letter-spacing: .14em; }
          .theme-switch { padding: 2px; gap: 0; }
          .theme-switch label { width: 25px; height: 25px; }
          .theme-switch label svg { width: 13px; height: 13px; }
          .btn-sm { min-height: 38px; padding: 0 12px; font-size: 12.5px; }
          .btn-sm .long { display: none; }
          .btn-sm .short { display: inline; }
          .btn-sm svg { display: none; }
          .hero { margin-top: -64px; padding: 116px 0 106px; }
          .hero-pill { font-size: 10px; letter-spacing: .08em; padding: 7px 12px 7px 10px; }
          .hero h1 { margin-top: 21px; font-size: clamp(2.5rem, 12vw, 3.35rem); }
          .hero-lead { margin-top: 20px; }
          .hero-actions { margin-top: 27px; }
          .hero-actions .btn { flex: 1 1 auto; }
          .hero-note { gap: 7px 14px; font-size: 12px; }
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
          .trust-bar { grid-template-columns: minmax(0, 1fr); padding: 6px 16px; border-radius: 24px; }
          .trust-item { border-left: 0; border-top: 1px solid var(--line); padding: 14px 4px; }
          .trust-item:nth-child(n+3) { border-top: 1px solid var(--line); }
          .trust-item:first-child { border-top: 0; }
          .trust-icon { width: 37px; height: 37px; border-radius: 12px; }
          .h2 { font-size: clamp(1.92rem, 8.6vw, 2.5rem); }
          .section-head { margin-bottom: 34px; }
          .layer, .feature, .status-col, .principle { padding: 23px; border-radius: 22px; }
          .steps li { grid-template-columns: 42px minmax(0, 1fr); gap: 14px; padding-bottom: 23px; }
          .step-num { width: 42px; height: 42px; border-radius: 13px; font-size: 11.5px; }
          .steps li:not(:last-child)::before { left: 20px; top: 44px; }
          .steps h3 { font-size: 21px; }
          .report-card { padding: 20px; }
          .report-card h3 { font-size: 23px; }
          .report-foot { align-items: flex-start; flex-direction: column; }
          .manifesto blockquote { font-size: 1.3rem; }
          .faq-list summary { padding: 17px; font-size: 14.5px; }
          .faq-body { padding: 0 17px 18px; font-size: 14px; }
          .cta-card { padding: 36px 23px; }
          .cta-card .hero-actions .btn { flex: 1 1 100%; }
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
              <svg class="brand-mark" viewBox="0 0 36 36" aria-hidden="true">
                <rect x="1.25" y="1.25" width="33.5" height="33.5" rx="11" fill="none" stroke="currentColor" stroke-opacity=".32" stroke-width="1.5"/>
                <path d="M7 24.5c4.5-8.5 11.5-12 22-10M8 18.5c4.8-7.3 12.2-10.3 20-8M11 29c5.5-5.4 11.2-6.8 18.5-5.2" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>
                <path d="M8 18.5c4.8-7.3 12.2-10.3 20-8M11 29c5.5-5.4 11.2-6.8 18.5-5.2" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" opacity=".55"/>
                <circle cx="16.5" cy="16.5" r="3.6" fill="currentColor"/>
              </svg>
              <span class="brand-text">Геоконтекст<small>от Cybercore</small></span>
            </a>
            <nav class="nav" aria-label="Основная навигация">
              <a href="#about">Зачем</a>
              <a href="#how">Как это работает</a>
              <a href="#features">Возможности</a>
              <a href="#principles">Принципы</a>
              <a href="#status">Статус</a>
              <a href="#faq">Вопросы</a>
            </nav>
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
              <a class="header-github" href="https://github.com/softqwak/geocontext" target="_blank" rel="noopener noreferrer" aria-label="Исходный код на GitHub">
                <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M9 19c-4 1.5-4-2.5-6-3m12 6v-3.5c0-1 .1-1.4-.5-2 2.8-.3 5.5-1.4 5.5-6a4.6 4.6 0 0 0-1.3-3.2 4.2 4.2 0 0 0-.1-3.2s-1.1-.3-3.5 1.3a12.3 12.3 0 0 0-6.2 0C6.5 2.8 5.4 3.1 5.4 3.1a4.2 4.2 0 0 0-.1 3.2A4.6 4.6 0 0 0 4 9.5c0 4.6 2.7 5.7 5.5 6-.6.6-.6 1.2-.5 2V22"/></svg>
                <span>GitHub</span>
              </a>
              <a class="btn btn-primary btn-sm" href="https://app.geocontext.ru/" aria-label="Войти в кабинет"><span class="long">Войти в кабинет</span><span class="short">Войти</span>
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
                <h1 id="hero-title">Что означает<br><em>расположение</em><br>объекта?</h1>
                <p class="hero-lead">Геоконтекст связывает геометрию места с документами, нормами и выводами — чтобы решение можно было проверить, а не принимать на веру.</p>
                <div class="hero-actions">
                  <a class="btn btn-primary" href="https://app.geocontext.ru/">Войти в кабинет
                    <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                  </a>
                  <a class="btn btn-quick" href="https://qwak.space/join" target="_blank" rel="noopener noreferrer">Создать агента на хабе
                    <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                  </a>
                  <a class="btn btn-quick" href="https://github.com/softqwak/geocontext/releases/tag/local-agent-0.3.0-alpha.1" target="_blank" rel="noopener noreferrer">Скачать локального агента
                    <svg class="dl" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v12m0 0 4.5-4.5M12 15 7.5 10.5M4 19h16"/></svg>
                  </a>
                  <a class="btn btn-ghost" href="#how">Как это работает
                    <svg class="down" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 5v14m-6-6 6 6 6-6"/></svg>
                  </a>
                </div>
                <p class="hero-note">
                  <span><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3 5 6v5c0 4.4 2.9 7.6 7 10 4.1-2.4 7-5.6 7-10V6l-7-3Z"/><path d="m9 12 2 2 4-4"/></svg>Вход через подтверждённого агента Cybercore</span>
                  <span><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3 5 6v5c0 4.4 2.9 7.6 7 10 4.1-2.4 7-5.6 7-10V6l-7-3Z"/><path d="m9 12 2 2 4-4"/></svg>Пароль агента не передаётся узлу</span>
                  <span><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 4v11m0 0 4-4M12 15l-4-4M5 20h14"/></svg>Быстрый старт: локальный агент 0.3.0-alpha.1</span>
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
                      <!-- Фоновая топография -->
                      <g fill="none" stroke="#8fc3ab" stroke-width="1" opacity=".11">
                        <path d="M-20 74C84 28 154 72 234 44s132-10 184 24"/>
                        <path d="M-20 108C88 62 158 104 238 78s130-8 180 24"/>
                        <path d="M-20 142C92 98 160 138 244 112s124-8 176 22"/>
                        <path d="M430 470c48-46 116-28 148-72s70-62 104-58"/>
                        <path d="M426 506c50-46 114-30 148-74s72-64 104-60"/>
                      </g>
                      <!-- Кварталы и дороги -->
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
                      <!-- Река -->
                      <path d="M660 20c-70 40-104 76-98 124s-26 80-76 106-12 82-48 114-46 82-48 150" fill="none" stroke="#15524b" stroke-width="24" stroke-linecap="round"/>
                      <path d="M660 20c-70 40-104 76-98 124s-26 80-76 106-12 82-48 114-46 82-48 150" fill="none" stroke="#4aa396" stroke-opacity=".38" stroke-width="1.5" stroke-linecap="round"/>
                      <!-- Зона -->
                      <polygon points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="#ffbe63" fill-opacity=".11"/>
                      <!-- Участок -->
                      <polygon points="126,134 322,98 388,226 338,374 160,388 102,252" fill="#c9ee6f" fill-opacity=".12"/>
                      <!-- Пересечение -->
                      <g clip-path="url(#parcel-clip)">
                        <polygon points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="#ffd56e" fill-opacity=".44"/>
                        <polygon points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="url(#hatch)"/>
                      </g>
                      <!-- Контуры -->
                      <polygon class="zone-flow" points="288,48 596,78 612,298 466,438 306,372 342,244 262,154" fill="none" stroke="#ffc56f" stroke-width="2" stroke-dasharray="7 6" stroke-linejoin="round"/>
                      <polygon points="126,134 322,98 388,226 338,374 160,388 102,252" fill="none" stroke="#d7f785" stroke-width="2.6" stroke-linejoin="round"/>
                      <g fill="#0c3028" stroke="#d7f785" stroke-width="2">
                        <circle cx="126" cy="134" r="4.2"/><circle cx="322" cy="98" r="4.2"/><circle cx="388" cy="226" r="4.2"/><circle cx="338" cy="374" r="4.2"/><circle cx="160" cy="388" r="4.2"/><circle cx="102" cy="252" r="4.2"/>
                      </g>
                      <!-- Маркер пересечения -->
                      <circle class="map-ping" cx="348" cy="236" r="23" fill="#ffe08a" opacity=".38"/>
                      <circle class="map-ping-2" cx="348" cy="236" r="16" fill="none" stroke="#ffe08a" stroke-width="1.4" opacity=".7"/>
                      <circle class="map-ping-3" cx="348" cy="236" r="16" fill="none" stroke="#c8f23f" stroke-width="1.3" opacity=".6"/>
                      <circle cx="348" cy="236" r="15" fill="#ffe08a" fill-opacity=".16" stroke="#ffe08a" stroke-opacity=".5" stroke-width="1.2"/>
                      <circle cx="348" cy="236" r="5.5" fill="#ffe08a" stroke="#0b2b24" stroke-width="2.2"/>
                      <!-- Масштаб и север -->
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
                    <p class="rp-q">Что означает пересечение участка с зоной 03?</p>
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

          <div class="trust-wrap">
            <div class="wrap">
              <div class="trust-bar" role="list" aria-label="Ключевые свойства Геоконтекста">
                <div class="trust-item" role="listitem">
                  <span class="trust-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="m8 7-5 5 5 5M16 7l5 5-5 5M14 4l-4 16"/></svg></span>
                  <div><b>MIT · открытый код</b><span>исходники, документация, поставка</span></div>
                </div>
                <div class="trust-item" role="listitem">
                  <span class="trust-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3 5 6v5c0 4.4 2.9 7.6 7 10 4.1-2.4 7-5.6 7-10V6l-7-3Z"/><path d="m9 12 2 2 4-4"/></svg></span>
                  <div><b>DID + P-256</b><span>подписанный вход через агента</span></div>
                </div>
                <div class="trust-item" role="listitem">
                  <span class="trust-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.5 4.5"/></svg></span>
                  <div><b>Локальный RAG</b><span>поиск по документам с цитатами</span></div>
                </div>
                <div class="trust-item" role="listitem">
                  <span class="trust-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="4" y="4" width="16" height="7" rx="2"/><rect x="4" y="13" width="16" height="7" rx="2"/><path d="M8 7.5h.01M8 16.5h.01"/></svg></span>
                  <div><b>Ваш узел</b><span>данные и модели под вашим контролем</span></div>
                </div>
              </div>
            </div>
          </div>

          <section class="section about" id="about" aria-labelledby="about-title">
            <div class="wrap">
              <div class="about-grid reveal">
                <div>
                  <p class="eyebrow">Зачем</p>
                  <h2 class="h2" id="about-title">Карта отвечает «где».<br><em>Геоконтекст</em> — «что это значит».</h2>
                </div>
                <div class="about-text">
                  <p class="section-lead">Расположение объекта становится значимым, когда с ним связаны документы, нормы и решения. Участок пересекает зону с особым режимом, у дома есть адрес и вид использования, а у каждого документа — своя редакция и область действия.</p>
                  <p>Геоконтекст собирает эти слои в одно исследование: что с чем сопоставлено, какие источники использованы и на чём держится вывод.</p>
                </div>
              </div>
              <div class="layers">
                <article class="layer layer-1 reveal">
                  <div class="layer-top">
                    <span class="layer-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="m3 6 6-3 6 3 6-3v15l-6 3-6-3-6 3V6Z"/><path d="M9 3v15M15 6v15"/></svg></span>
                    <span class="layer-num" aria-hidden="true">01</span>
                  </div>
                  <h3>Геометрия</h3>
                  <p>Границы участков, зон и объектов как версионируемые GeoJSON-слои. Координаты и редакции — основа для воспроизводимых пространственных отношений.</p>
                  <div class="layer-tags"><span class="tag">GeoJSON</span><span class="tag">версии слоёв</span><span class="tag">карта</span></div>
                </article>
                <article class="layer layer-2 reveal">
                  <div class="layer-top">
                    <span class="layer-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M5 3h10l4 4v14H5V3Z"/><path d="M15 3v4h4M8.5 12h7M8.5 16h5"/></svg></span>
                    <span class="layer-num" aria-hidden="true">02</span>
                  </div>
                  <h3>Контекст</h3>
                  <p>Библиотека документов и локальный RAG: поиск находит релевантные фрагменты, а ответ приходит вместе с проверяемыми цитатами и ссылками на редакции.</p>
                  <div class="layer-tags"><span class="tag">локальный RAG</span><span class="tag">цитаты</span><span class="tag">редакции</span></div>
                </article>
                <article class="layer layer-3 reveal">
                  <div class="layer-top">
                    <span class="layer-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M12 3v3M12 18v3M3 12h3M18 12h3M5.6 5.6l2.1 2.1M16.3 16.3l2.1 2.1M18.4 5.6l-2.1 2.1M7.7 16.3l-2.1 2.1"/><circle cx="12" cy="12" r="3.5"/></svg></span>
                    <span class="layer-num" aria-hidden="true">03</span>
                  </div>
                  <h3>Вывод</h3>
                  <p>Исследование связывает вопрос, материалы и запуск в отчёт с основаниями. Результат можно проверить, сравнить с прошлыми версиями и выгрузить в JSON или GeoJSON.</p>
                  <div class="layer-tags"><span class="tag">отчёт</span><span class="tag">история запусков</span><span class="tag">экспорт</span></div>
                </article>
              </div>
            </div>
          </section>

          <section class="section how" id="how" aria-labelledby="how-title">
            <div class="wrap">
              <div class="how-grid">
                <div>
                  <div class="reveal">
                    <p class="eyebrow">Как это работает</p>
                    <h2 class="h2" id="how-title">От вопроса к проверяемому выводу — четыре шага.</h2>
                  </div>
                  <ol class="steps">
                    <li class="reveal">
                      <span class="step-num" aria-hidden="true">01</span>
                      <div><h3>Соберите библиотеку</h3><p>Загрузите документы и пространственные данные. Версии материалов сохраняются, а оригиналы остаются на вашем узле.</p></div>
                    </li>
                    <li class="reveal">
                      <span class="step-num" aria-hidden="true">02</span>
                      <div><h3>Сформулируйте исследование</h3><p>Опишите вопрос, выберите контекст и материалы. Каждый запуск фиксирует, какие именно версии источников в нём участвуют.</p></div>
                    </li>
                    <li class="reveal">
                      <span class="step-num" aria-hidden="true">03</span>
                      <div><h3>Запустите поиск и анализ</h3><p>Локальный RAG найдёт релевантные фрагменты и проверит цитаты. Для генерации итогового ответа можно подключить внешнюю LLM и в любой момент сменить её.</p></div>
                    </li>
                    <li class="reveal">
                      <span class="step-num" aria-hidden="true">04</span>
                      <div><h3>Проверьте вывод</h3><p>Отчёт содержит ответ, основания и ссылки на источники. Его можно сравнить с прошлыми запусками и выгрузить в JSON или GeoJSON.</p></div>
                    </li>
                  </ol>
                </div>
                <div class="report-wrap reveal">
                  <figure class="report-card">
                    <div class="report-meta">
                      <span class="map-window"><span class="map-dots" aria-hidden="true"><i></i><i></i><i></i></span><span class="chip chip-green">Пример отчёта</span></span>
                      <span class="report-state"><i aria-hidden="true"></i>Готов</span>
                    </div>
                    <span class="label">Вопрос исследования</span>
                    <h3>Что означает пересечение участка с зоной 03?</h3>
                    <div class="answer">
                      <span class="label">Вывод</span>
                      <p>Участок частично попадает в зону с особым режимом. В границах пересечения действуют ограничения по виду использования территории.</p>
                    </div>
                    <div class="cites">
                      <span class="label">Основания</span>
                      <div class="cite">
                        <span class="cite-num">1</span>
                        <div><b>Регламент зоны, п. 4.2</b><span>редакция 4 · цитата проверена по источнику</span></div>
                      </div>
                      <div class="cite">
                        <span class="cite-num">2</span>
                        <div><b>Карта зон, слой 03</b><span>редакция 12 · GeoJSON</span></div>
                      </div>
                    </div>
                    <figcaption class="report-foot">
                      <span>Запуск № 18 · 12.12.2026</span>
                      <span>Иллюстрация интерфейса</span>
                    </figcaption>
                  </figure>
                </div>
              </div>
            </div>
          </section>

          <section class="section" id="features" aria-labelledby="features-title">
            <div class="wrap">
              <div class="section-head center reveal">
                <p class="eyebrow">Возможности</p>
                <h2 class="h2" id="features-title">Всё для исследования, где важны основания.</h2>
                <p class="section-lead">Библиотека, поиск, версии и отчёты — в одном контуре. Вы видите не только ответ, но и путь к нему.</p>
              </div>
              <div class="features-grid">
                <article class="feature span-7 reveal">
                  <span class="feature-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.5 4.5M8.5 11h5M11 8.5v5"/></svg></span>
                  <h3>Поиск, которому можно доверять</h3>
                  <p>Гибридный поиск по документам, реранжирование и проверка цитат. Ответ собирается из ваших источников, а не из памяти модели.</p>
                  <div class="rag-sample" aria-hidden="true">
                    <div class="rag-query"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="11" cy="11" r="6.5"/><path d="m16 16 4 4"/></svg>Где действуют ограничения по участку?</div>
                    <div class="rag-bars"><i></i><i></i><i></i></div>
                    <div class="rag-cite"><b>1</b>фрагмент найден в редакции 4 · цитата подтверждена</div>
                  </div>
                  <div class="tags tags-after-sample"><span class="tag">локальный RAG</span><span class="tag">реранкер</span><span class="tag">цитаты</span></div>
                </article>
                <article class="feature span-5 reveal">
                  <span class="feature-icon amber" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="m12 3 9 5-9 5-9-5 9-5Z"/><path d="m3 12 9 5 9-5M3 16l9 5 9-5"/></svg></span>
                  <h3>Исследования и версии</h3>
                  <p>Неизменяемые версии материалов, вопросов и отчётов. Видно, какие редакции источников использованы в каждом запуске, и чем один запуск отличается от другого.</p>
                  <div class="tags"><span class="tag">версии</span><span class="tag">история запусков</span><span class="tag">экспорт</span></div>
                </article>
                <article class="feature span-5 reveal">
                  <span class="feature-icon coral" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><circle cx="8" cy="15" r="4"/><path d="m11 12 8-8M16 7l3 3M13 10l2 2"/></svg></span>
                  <h3>Вход через вашего агента</h3>
                  <p>Подтверждённый агент Cybercore подписывает вход ключом P-256. Пароль агента остаётся у него и на узел не передаётся.</p>
                  <div class="flow" aria-label="Схема входа: браузер, агент, подпись P-256, сессия">
                    <span>Браузер</span><b aria-hidden="true">→</b><span>Агент</span><b aria-hidden="true">→</b><span class="key">Подпись P-256</span><b aria-hidden="true">→</b><span>Сессия</span>
                  </div>
                </article>
                <article class="feature span-7 reveal">
                  <span class="feature-icon" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><rect x="3" y="4" width="18" height="16" rx="3"/><path d="M3 9h18M9 9v11"/></svg></span>
                  <h3>Кабинет владельца</h3>
                  <p>Личная статистика, состояние узла, карта сервисов, настройки локального RAG и подключение внешней LLM — в одном рабочем пространстве. Права владельца подтверждаются сервером.</p>
                  <div class="tags"><span class="tag">мониторинг узла</span><span class="tag">настройки RAG</span><span class="tag">ключ LLM</span><span class="tag">аудит</span></div>
                </article>
                <article class="feature span-6 reveal">
                  <span class="feature-icon amber" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="M13 2 4 14h7l-1 8 9-12h-7l1-8Z"/></svg></span>
                  <h3>Свобода вычислителя</h3>
                  <p>Библиотека, поиск и сохранённые результаты остаются доступными без внешней LLM. Для генерации можно подключить OpenAI-совместимый API: ключ хранится зашифрованным и не возвращается в браузер.</p>
                  <div class="tags"><span class="tag">выбор LLM</span><span class="tag">write-only ключ</span><span class="tag">локальные модели</span></div>
                </article>
                <article class="feature span-6 reveal">
                  <span class="feature-icon coral" aria-hidden="true"><svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="m8 7-5 5 5 5M16 7l5 5-5 5M14 4l-4 16"/></svg></span>
                  <h3>Открытый код и переносимость</h3>
                  <p>MIT-лицензия, открытая документация, Docker-поставка и переносимый комплект для Windows. Узел можно развернуть независимо и адаптировать под свои задачи.</p>
                  <div class="tags"><span class="tag">MIT</span><span class="tag">Docker</span><span class="tag">Windows</span><span class="tag">API v2</span></div>
                </article>
              </div>
            </div>
          </section>

          <section class="section principles on-dark" id="principles" aria-labelledby="principles-title">
            <svg class="hero-contours" viewBox="0 0 1440 760" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
              <g fill="none" stroke="#c7e8d9" stroke-width="1.1" opacity=".1">
                <path d="M-100 120C180 20 380 210 620 90S1000 220 1240 90c110-56 210-30 300-80"/>
                <path d="M-100 200C180 100 380 290 620 170S1000 300 1240 170c110-56 210-30 300-80"/>
                <path d="M-100 620C200 520 420 700 680 580S1040 720 1280 600c80-40 160-30 240-60"/>
              </g>
            </svg>
            <div class="wrap">
              <div class="section-head reveal">
                <p class="eyebrow">Принципы</p>
                <h2 class="h2" id="principles-title">Технологии служат владельцу данных, а не наоборот.</h2>
                <p class="section-lead">Геоконтекст строится вокруг трёх вопросов: можно ли проверить вывод, остаются ли данные у владельца и можно ли заменить вычислителя, не теряя доступ к работе.</p>
              </div>
              <div class="principles-grid">
                <article class="principle reveal">
                  <span class="num">01</span>
                  <h3>Проверяемый вывод</h3>
                  <p>У результата видны основания: версии источников, цитаты, модель и параметры запуска. История версий не переписывается, а ключевые действия попадают в журнал аудита.</p>
                </article>
                <article class="principle reveal">
                  <span class="num">02</span>
                  <h3>Суверенитет владельца</h3>
                  <p>Данные по умолчанию остаются на вашем узле. Передача наружу — только по явному решению: вы выбираете, какие сведения и какому вычислителю отправить.</p>
                </article>
                <article class="principle reveal">
                  <span class="num">03</span>
                  <h3>Независимость от вычислителя</h3>
                  <p>Отключение или смена LLM не лишает доступа к библиотеке, поиску и сохранённым результатам. Владение информацией не должно зависеть от владения вычислениями.</p>
                </article>
                <article class="principle reveal">
                  <span class="num">04</span>
                  <h3>Открытость и переносимость</h3>
                  <p>Код открыт под MIT, форматы данных открыты, а комплект поставки позволяет развернуть узел без инфраструктуры автора и изменить его под свои задачи.</p>
                </article>
              </div>
              <figure class="manifesto reveal">
                <span class="manifesto-mark" aria-hidden="true">«</span>
                <div>
                  <blockquote>Владение информацией не должно зависеть от владения вычислительными ресурсами.</blockquote>
                  <cite>Из концепции Геоконтекста · принцип V</cite>
                </div>
              </figure>
            </div>
          </section>

          <section class="section" id="status" aria-labelledby="status-title">
            <div class="wrap">
              <div class="section-head reveal">
                <p class="eyebrow">Статус</p>
                <h2 class="h2" id="status-title">Честно о том, что уже работает.</h2>
                <p class="section-lead">Проект развивается в открытую. Ниже — фактическое состояние версии <span class="nowrap">0.3.0-alpha.1</span>: без обещаний, которые ещё не реализованы.</p>
              </div>
              <div class="status-grid">
                <article class="status-col status-now reveal">
                  <div class="status-head"><span class="status-dot" aria-hidden="true"></span><h3>Уже в alpha-версии</h3></div>
                  <ul>
                    <li>Личный кабинет, библиотека материалов и версии</li>
                    <li>Исследования, запуски и отчёты с цитатами</li>
                    <li>Локальный RAG: поиск, реранкер, настройки</li>
                    <li>Вход через внешнего агента по VIEWER-ASSERTION/2</li>
                    <li>Внешняя LLM: зашифрованный ключ и генерация</li>
                    <li>Журнал аудита, подписи объектов и экспорт</li>
                  </ul>
                </article>
                <article class="status-col status-next reveal">
                  <div class="status-head"><span class="status-dot" aria-hidden="true"></span><h3>В разработке</h3></div>
                  <ul>
                    <li>Геометрический анализ: пересечения, DE-9IM, оценка качества</li>
                    <li>Пространственные предикаты и производные GeoJSON-слои</li>
                    <li>Связи и репликация между независимыми узлами</li>
                    <li>Фоновые операции и сценарии обслуживания</li>
                    <li>Калибровка индексов полноты и логической связи</li>
                  </ul>
                </article>
                <article class="status-col status-later reveal">
                  <div class="status-head"><span class="status-dot" aria-hidden="true"></span><h3>В планах</h3></div>
                  <ul>
                    <li>Обмен разрешёнными выводами между узлами</li>
                    <li>Распределённое хранение и проверка копий</li>
                    <li>Ранжирование версий интерпретаций по индексам G / S / C / Q</li>
                    <li>Менеджер обновлений для автономных установок</li>
                    <li>Расширение геометрического модуля и работа с погрешностями координат</li>
                  </ul>
                </article>
              </div>
              <p class="status-note reveal">Проект находится в активной разработке: состав функций и интерфейсы могут меняться. Следить за изменениями можно в <a href="https://github.com/softqwak/geocontext" target="_blank" rel="noopener noreferrer">репозитории на GitHub</a>.</p>
            </div>
          </section>

          <section class="section faq" id="faq" aria-labelledby="faq-title">
            <div class="wrap faq-grid">
              <div class="faq-intro reveal">
                <p class="eyebrow">Вопросы</p>
                <h2 class="h2" id="faq-title">Коротко о главном.</h2>
                <p class="section-lead">Как устроены вход, хранение данных и границы применимости.</p>
                <a class="text-link" href="https://github.com/softqwak/geocontext/issues" target="_blank" rel="noopener noreferrer">Задать вопрос на GitHub
                  <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                </a>
              </div>
              <div class="faq-list reveal">
                <details open>
                  <summary>Как войти в кабинет?</summary>
                  <div class="faq-body">Кабинет находится на <a href="https://app.geocontext.ru/">app.geocontext.ru</a>. Вход возможен только через подтверждённого агента Cybercore: агент подтверждает вашу личность и подписывает утверждение, а пароль агента на узел не передаётся. Если агента ещё нет, его можно <a href="https://qwak.space/join" target="_blank" rel="noopener noreferrer">создать на хабе Cybercore</a>.</div>
                </details>
                <details>
                  <summary>Как быстро попробовать Геоконтекст?</summary>
                  <div class="faq-body">Скачайте <a href="https://github.com/softqwak/geocontext/releases/tag/local-agent-0.3.0-alpha.1" target="_blank" rel="noopener noreferrer">локального агента 0.3.0-alpha.1</a> из релиза на GitHub и запустите его на своём компьютере — это быстрый старт, чтобы попробовать проект без публикации узла в интернете. Затем откройте <a href="https://app.geocontext.ru/">кабинет</a> и войдите через этого агента: пароль агента остаётся у вас и на узел не передаётся.</div>
                </details>
                <details>
                  <summary>Где хранятся мои данные?</summary>
                  <div class="faq-body">Библиотека, материалы, история и результаты исследований хранятся на узле. Наружу уходят только те сведения, которые вы явно решили передать, например запрос к подключённой внешней LLM. Ключ LLM хранится на сервере в зашифрованном виде и не возвращается в браузер.</div>
                </details>
                <details>
                  <summary>Обязательна ли внешняя LLM?</summary>
                  <div class="faq-body">Нет. Библиотека, поиск по документам и чтение сохранённых результатов работают без неё. Внешняя LLM нужна для генерации итогового текста; поставщика и модель можно сменить, а доступ к вашим данным при этом сохраняется.</div>
                </details>
                <details>
                  <summary>Можно ли развернуть Геоконтекст у себя?</summary>
                  <div class="faq-body">Да. Код открыт под лицензией MIT. Есть Docker-поставка и переносимый комплект для Windows; инструкции и профили установки находятся в репозиториях <a href="https://github.com/softqwak/geocontext" target="_blank" rel="noopener noreferrer">geocontext</a> и <a href="https://github.com/softqwak/geocontext-distribution" target="_blank" rel="noopener noreferrer">geocontext-distribution</a>.</div>
                </details>
                <details>
                  <summary>Заменяет ли Геоконтекст юридическую консультацию?</summary>
                  <div class="faq-body">Нет. Это инструмент для исследования и проверки оснований. Он показывает источники и цитаты, но ответственность за решение и сверку с официальными документами остаётся за пользователем.</div>
                </details>
              </div>
            </div>
          </section>

          <section class="cta" aria-labelledby="cta-title">
            <div class="wrap">
              <div class="cta-card reveal">
                <svg class="cta-contours" viewBox="0 0 1180 440" preserveAspectRatio="xMaxYMid slice" aria-hidden="true">
                  <g fill="none" stroke="#d7f0e3" stroke-width="1.1" opacity=".14">
                    <path d="M520 40c120 90 240 96 380 30s230-20 340 50"/>
                    <path d="M500 100c126 94 252 100 396 32s240-20 354 52"/>
                    <path d="M480 164c132 96 266 102 414 34s250-22 366 52"/>
                    <path d="M560 420c120-72 232-74 370-18s220 10 320-50"/>
                    <path d="M550 376c122-74 236-76 376-18s222 8 322-52"/>
                  </g>
                  <g fill="none" stroke="#c9ee6f" stroke-width="1.2" opacity=".32">
                    <circle cx="1010" cy="134" r="118"/><circle cx="1010" cy="134" r="76"/><circle cx="1010" cy="134" r="36"/>
                  </g>
                  <circle cx="1010" cy="134" r="5" fill="#c9ee6f"/>
                </svg>
                <div class="cta-content">
                  <p class="eyebrow">Начните исследование</p>
                  <h2 class="h2" id="cta-title"><span class="nowrap">Ваш контекст.</span> <span class="nowrap">Ваш узел.</span><br><em>Ваши выводы.</em></h2>
                  <p>Откройте кабинет через подтверждённого агента или разверните собственную копию Геоконтекста — с открытым кодом и данными под вашим контролем.</p>
                  <div class="hero-actions">
                    <a class="btn btn-primary" href="https://app.geocontext.ru/">Войти в кабинет
                      <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                    </a>
                    <a class="btn btn-quick" href="https://qwak.space/join" target="_blank" rel="noopener noreferrer">Создать агента на хабе
                      <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                    </a>
                    <a class="btn btn-quick" href="https://github.com/softqwak/geocontext/releases/tag/local-agent-0.3.0-alpha.1" target="_blank" rel="noopener noreferrer">Скачать локального агента
                      <svg class="dl" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M12 3v12m0 0 4.5-4.5M12 15 7.5 10.5M4 19h16"/></svg>
                    </a>
                    <a class="btn btn-ghost" href="https://github.com/softqwak/geocontext-distribution" target="_blank" rel="noopener noreferrer">Развернуть у себя
                      <svg class="arrow" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M7 17 17 7M8 7h9v9"/></svg>
                    </a>
                  </div>
                  <p class="cta-note">
                    <svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path d="M12 11v5M12 8h.01"/></svg>
                    Для входа в публичный кабинет нужен подтверждённый агент Cybercore.
                  </p>
                </div>
              </div>
            </div>
          </section>
        </main>

        <footer class="site-footer">
          <div class="wrap">
            <div class="footer-grid">
              <div class="footer-brand">
                <a class="brand" href="#top" aria-label="Геоконтекст — наверх">
                  <svg class="brand-mark" viewBox="0 0 36 36" aria-hidden="true">
                    <rect x="1.25" y="1.25" width="33.5" height="33.5" rx="11" fill="none" stroke="currentColor" stroke-opacity=".32" stroke-width="1.5"/>
                    <path d="M7 24.5c4.5-8.5 11.5-12 22-10M8 18.5c4.8-7.3 12.2-10.3 20-8M11 29c5.5-5.4 11.2-6.8 18.5-5.2" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/>
                    <path d="M8 18.5c4.8-7.3 12.2-10.3 20-8M11 29c5.5-5.4 11.2-6.8 18.5-5.2" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" opacity=".55"/>
                    <circle cx="16.5" cy="16.5" r="3.6" fill="currentColor"/>
                  </svg>
                  <span class="brand-text">Геоконтекст<small>от Cybercore</small></span>
                </a>
                <p>Открытый инструмент для исследований, в которых расположение объекта обретает смысл, а вывод можно проверить.</p>
              </div>
              <div>
                <p class="footer-title">Продукт</p>
                <ul class="footer-links">
                  <li><a href="https://app.geocontext.ru/">Кабинет</a></li>
                  <li><a href="#about">Зачем</a></li>
                  <li><a href="#how">Как это работает</a></li>
                  <li><a href="#features">Возможности</a></li>
                  <li><a href="#status">Статус</a></li>
                </ul>
              </div>
              <div>
                <p class="footer-title">Ресурсы</p>
                <ul class="footer-links">
                  <li><a href="https://qwak.space/join" target="_blank" rel="noopener noreferrer">Создать агента на хабе</a></li>
                  <li><a href="https://github.com/softqwak/geocontext/releases/tag/local-agent-0.3.0-alpha.1" target="_blank" rel="noopener noreferrer">Локальный агент · быстрый старт</a></li>
                  <li><a href="https://github.com/softqwak/geocontext" target="_blank" rel="noopener noreferrer">Исходный код</a></li>
                  <li><a href="https://github.com/softqwak/geocontext/tree/main/docs" target="_blank" rel="noopener noreferrer">Документация</a></li>
                  <li><a href="https://github.com/softqwak/geocontext-distribution" target="_blank" rel="noopener noreferrer">Комплект поставки</a></li>
                  <li><a href="https://github.com/softqwak/geocontext/blob/main/LICENSE" target="_blank" rel="noopener noreferrer">Лицензия MIT</a></li>
                </ul>
              </div>
            </div>
            <div class="node-id">
              <div class="node-id-head"><b>Идентификатор публичного узла</b><span>DID · P-256</span></div>
              <code class="did">{{WebUtility.HtmlEncode(did)}}</code>
              <p>Постоянный идентификатор сервиса. Используйте его при регистрации callback <code>https://app.geocontext.ru/auth/callback</code> в агенте Cybercore.</p>
            </div>
            <div class="footer-bottom">
              <span>© 2026 Cybercore · Геоконтекст распространяется под лицензией MIT</span>
              <span><a href="#top">Наверх ↑</a></span>
            </div>
          </div>
        </footer>
        </body>
        </html>
        """;
}
