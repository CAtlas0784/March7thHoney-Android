namespace March7thHoney.WebServer.Pages;

public static class PlayerConsoleStyles
{
    public static string Render()
    {
        return """
    :root {
      color-scheme: light dark;
      --bg-l: #f5f6f8; --bg-d: #0d1117;
      --bg-2-l: #edeff3; --bg-2-d: #131820;
      --panel-l: #ffffff; --panel-d: #161b23;
      --panel-2-l: #f9fafb; --panel-2-d: #1c222d;
      --panel-3-l: #eef1f5; --panel-3-d: #252d3a;
      --line-l: #e1e5eb; --line-d: #2b3341;
      --line-2-l: #cdd4de; --line-2-d: #3a4456;
      --ink-l: #111827; --ink-d: #e6edf3;
      --muted-l: #4b5563; --muted-d: #9ca3af;
      --soft-l: #6b7280; --soft-d: #6e7681;
      --accent-l: #1d4ed8; --accent-d: #4f86f7;
      --accent-2-l: #1e40af; --accent-2-d: #79a6ff;
      --accent-soft-l: rgba(29, 78, 216, 0.09); --accent-soft-d: rgba(79, 134, 247, 0.16);
      --green-l: #15803d; --green-d: #3fb950;
      --green-soft-l: rgba(21, 128, 61, 0.10); --green-soft-d: rgba(63, 185, 80, 0.15);
      --amber-l: #b45309; --amber-d: #d29922;
      --amber-soft-l: rgba(180, 83, 9, 0.11); --amber-soft-d: rgba(210, 153, 34, 0.16);
      --red-l: #b91c1c; --red-d: #f85149;
      --red-soft-l: rgba(185, 28, 28, 0.09); --red-soft-d: rgba(248, 81, 73, 0.15);

      --bg: var(--bg-l); --bg-2: var(--bg-2-l);
      --panel: var(--panel-l); --panel-2: var(--panel-2-l); --panel-3: var(--panel-3-l);
      --line: var(--line-l); --line-2: var(--line-2-l);
      --ink: var(--ink-l); --muted: var(--muted-l); --soft: var(--soft-l);
      --accent: var(--accent-l); --accent-2: var(--accent-2-l); --accent-soft: var(--accent-soft-l);
      --green: var(--green-l); --green-soft: var(--green-soft-l);
      --amber: var(--amber-l); --amber-soft: var(--amber-soft-l);
      --red: var(--red-l); --red-soft: var(--red-soft-l);
      --shadow: 0 8px 24px rgba(15, 23, 42, 0.08);
      --scroll-thumb: #9aa3b2;

      --radius: 8px;
      --radius-sm: 6px;
      --radius-xs: 4px;
      --topbar: 52px;
      --font: -apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Hiragino Sans GB", "Microsoft YaHei", "Noto Sans SC", sans-serif;
      --mono: ui-monospace, "JetBrains Mono", "Cascadia Code", "SFMono-Regular", Consolas, Menlo, monospace;

      @media (prefers-color-scheme: dark) {
        --bg: var(--bg-d); --bg-2: var(--bg-2-d);
        --panel: var(--panel-d); --panel-2: var(--panel-2-d); --panel-3: var(--panel-3-d);
        --line: var(--line-d); --line-2: var(--line-2-d);
        --ink: var(--ink-d); --muted: var(--muted-d); --soft: var(--soft-d);
        --accent: var(--accent-d); --accent-2: var(--accent-2-d); --accent-soft: var(--accent-soft-d);
        --green: var(--green-d); --green-soft: var(--green-soft-d);
        --amber: var(--amber-d); --amber-soft: var(--amber-soft-d);
        --red: var(--red-d); --red-soft: var(--red-soft-d);
        --shadow: 0 12px 32px rgba(0, 0, 0, 0.42);
        --scroll-thumb: #4b5565;
      }

      &:has(> head > meta[name="color-scheme"][content="dark"]) {
        color-scheme: dark;
        --bg: var(--bg-d); --bg-2: var(--bg-2-d);
        --panel: var(--panel-d); --panel-2: var(--panel-2-d); --panel-3: var(--panel-3-d);
        --line: var(--line-d); --line-2: var(--line-2-d);
        --ink: var(--ink-d); --muted: var(--muted-d); --soft: var(--soft-d);
        --accent: var(--accent-d); --accent-2: var(--accent-2-d); --accent-soft: var(--accent-soft-d);
        --green: var(--green-d); --green-soft: var(--green-soft-d);
        --amber: var(--amber-d); --amber-soft: var(--amber-soft-d);
        --red: var(--red-d); --red-soft: var(--red-soft-d);
        --shadow: 0 12px 32px rgba(0, 0, 0, 0.42);
        --scroll-thumb: #4b5565;
      }

      &:has(> head > meta[name="color-scheme"][content="light"]) {
        color-scheme: light;
        --bg: var(--bg-l); --bg-2: var(--bg-2-l);
        --panel: var(--panel-l); --panel-2: var(--panel-2-l); --panel-3: var(--panel-3-l);
        --line: var(--line-l); --line-2: var(--line-2-l);
        --ink: var(--ink-l); --muted: var(--muted-l); --soft: var(--soft-l);
        --accent: var(--accent-l); --accent-2: var(--accent-2-l); --accent-soft: var(--accent-soft-l);
        --green: var(--green-l); --green-soft: var(--green-soft-l);
        --amber: var(--amber-l); --amber-soft: var(--amber-soft-l);
        --red: var(--red-l); --red-soft: var(--red-soft-l);
        --shadow: 0 8px 24px rgba(15, 23, 42, 0.08);
        --scroll-thumb: #9aa3b2;
      }

      @supports (color: light-dark(white, black)) {
        --bg: light-dark(var(--bg-l), var(--bg-d));
        --bg-2: light-dark(var(--bg-2-l), var(--bg-2-d));
        --panel: light-dark(var(--panel-l), var(--panel-d));
        --panel-2: light-dark(var(--panel-2-l), var(--panel-2-d));
        --panel-3: light-dark(var(--panel-3-l), var(--panel-3-d));
        --line: light-dark(var(--line-l), var(--line-d));
        --line-2: light-dark(var(--line-2-l), var(--line-2-d));
        --ink: light-dark(var(--ink-l), var(--ink-d));
        --muted: light-dark(var(--muted-l), var(--muted-d));
        --soft: light-dark(var(--soft-l), var(--soft-d));
        --accent: light-dark(var(--accent-l), var(--accent-d));
        --accent-2: light-dark(var(--accent-2-l), var(--accent-2-d));
        --accent-soft: light-dark(var(--accent-soft-l), var(--accent-soft-d));
        --green: light-dark(var(--green-l), var(--green-d));
        --green-soft: light-dark(var(--green-soft-l), var(--green-soft-d));
        --amber: light-dark(var(--amber-l), var(--amber-d));
        --amber-soft: light-dark(var(--amber-soft-l), var(--amber-soft-d));
        --red: light-dark(var(--red-l), var(--red-d));
        --red-soft: light-dark(var(--red-soft-l), var(--red-soft-d));
        --scroll-thumb: light-dark(#9aa3b2, #4b5565);
      }

      accent-color: var(--accent);
      scrollbar-color: var(--scroll-thumb) transparent;
    }

    * { box-sizing: border-box; }
    html { height: 100%; }
    body {
      margin: 0;
      min-height: 100vh;
      background: var(--bg);
      color: var(--ink);
      font-family: var(--font);
      font-size: 13.5px;
      line-height: 1.48;
      font-variant-numeric: tabular-nums;
      -webkit-font-smoothing: antialiased;
      -moz-osx-font-smoothing: grayscale;
    }
    a { color: var(--accent-2); text-decoration: none; }
    a:hover { text-decoration: underline; }
    h1, h2, h3 { margin: 0; font-weight: 600; letter-spacing: -0.01em; }
    h1 { font-size: 19px; }
    h2 { font-size: 16px; }
    h3 { font-size: 14px; }
    p { margin: 0; }
    code, pre, .mono { font-family: var(--mono); font-size: 12px; font-variant-numeric: tabular-nums; }
    pre { margin: 0; white-space: pre-wrap; overflow-wrap: anywhere; }
    .hidden { display: none !important; }
    .muted { color: var(--muted); }
    .small { font-size: 12px; }
    .grow { flex: 1; min-width: 0; }
    .stack { display: flex; flex-direction: column; gap: 12px; }
    .row { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .space-between { justify-content: space-between; }
    .eyebrow {
      margin: 0 0 2px;
      color: var(--soft);
      font-size: 11px;
      font-weight: 600;
      letter-spacing: 0.06em;
      text-transform: uppercase;
    }
    ::selection { background: var(--accent-soft); }
    *:focus-visible { outline: 2px solid var(--accent); outline-offset: 2px; }

    [data-theme-toggle] .icon-moon { display: none; }
    @media (prefers-color-scheme: dark) {
      :root:not(:has(> head > meta[name="color-scheme"][content="light"])) [data-theme-toggle] .icon-sun { display: none; }
      :root:not(:has(> head > meta[name="color-scheme"][content="light"])) [data-theme-toggle] .icon-moon { display: block; }
    }
    :root:has(> head > meta[name="color-scheme"][content="dark"]) [data-theme-toggle] .icon-sun { display: none; }
    :root:has(> head > meta[name="color-scheme"][content="dark"]) [data-theme-toggle] .icon-moon { display: block; }

    /* ---------------------------------------------------------- controls */
    button, input, select, textarea { font: inherit; color: inherit; }
    button { border: 0; background: none; cursor: pointer; }
    input, select, textarea {
      width: 100%;
      min-height: 34px;
      padding: 6px 10px;
      border: 1px solid var(--line-2);
      border-radius: var(--radius-sm);
      background: var(--panel);
      color: var(--ink);
      outline: none;
      transition: border-color .12s ease, box-shadow .12s ease;
    }
    input:focus, select:focus, textarea:focus { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
    input[type="checkbox"], input[type="radio"] { width: 15px; height: 15px; min-height: 0; padding: 0; accent-color: var(--accent); }
    select {
      appearance: none;
      padding-right: 28px;
      background-image: linear-gradient(45deg, transparent 50%, var(--muted) 50%), linear-gradient(135deg, var(--muted) 50%, transparent 50%);
      background-position: calc(100% - 14px) 14px, calc(100% - 9px) 14px;
      background-size: 5px 5px;
      background-repeat: no-repeat;
    }
    .field { display: flex; flex-direction: column; gap: 5px; min-width: 0; }
    .field > span { color: var(--muted); font-size: 12px; font-weight: 500; }
    .input-row { display: flex; align-items: center; gap: 6px; }
    .input-row > input, .input-row > select { flex: 1; min-width: 0; }
    .remember { display: inline-flex; align-items: center; gap: 8px; color: var(--muted); font-size: 12.5px; cursor: pointer; user-select: none; }

    .btn {
      display: inline-flex;
      align-items: center;
      justify-content: center;
      gap: 6px;
      min-height: 34px;
      padding: 0 13px;
      border: 1px solid var(--line-2);
      border-radius: var(--radius-sm);
      background: var(--panel);
      color: var(--ink);
      font-size: 13px;
      font-weight: 500;
      white-space: nowrap;
      transition: background .12s ease, border-color .12s ease, opacity .12s ease;
    }
    .btn:hover:not(:disabled) { background: var(--panel-3); }
    .btn:disabled { opacity: .45; cursor: not-allowed; }
    .btn.primary { background: var(--accent); border-color: var(--accent); color: #fff; font-weight: 600; }
    .btn.primary:hover:not(:disabled) { background: var(--accent-2); border-color: var(--accent-2); color: #fff; }
    .btn.ghost { background: transparent; border-color: var(--line); color: var(--muted); }
    .btn.ghost:hover:not(:disabled) { border-color: var(--line-2); background: var(--panel-2); color: var(--ink); }
    .btn.danger { background: transparent; border-color: rgba(185, 28, 28, 0.45); color: var(--red); }
    .btn.danger:hover:not(:disabled) { background: var(--red-soft); border-color: var(--red); }
    .btn.small { min-height: 28px; padding: 0 9px; font-size: 12px; }
    .btn.block { width: 100%; }
    .icon-btn { display: inline-grid; place-items: center; width: 32px; height: 32px; border-radius: var(--radius-sm); color: var(--muted); }
    .icon-btn:hover { background: var(--panel-3); color: var(--ink); }

    .segmented { display: inline-flex; padding: 2px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg-2); gap: 2px; flex-wrap: wrap; }
    .segmented button { min-height: 27px; padding: 0 10px; border-radius: var(--radius-xs); color: var(--muted); font-weight: 500; font-size: 12px; }
    .segmented button.active { background: var(--panel); color: var(--ink); box-shadow: 0 1px 2px rgba(0,0,0,0.06); }

    .chip { display: inline-flex; align-items: center; gap: 4px; min-height: 20px; padding: 1px 7px; border: 1px solid var(--line); border-radius: var(--radius-xs); background: var(--panel-2); color: var(--ink); font-size: 11.5px; font-weight: 500; white-space: nowrap; }
    .chip.subtle { background: transparent; color: var(--muted); }
    .chip.good { background: var(--green-soft); border-color: transparent; color: var(--green); }
    .chip.warn { background: var(--amber-soft); border-color: transparent; color: var(--amber); }
    .chip.bad { background: var(--red-soft); border-color: transparent; color: var(--red); }
    .chip.accent { background: var(--accent-soft); border-color: transparent; color: var(--accent-2); }
    .chip.clickable { cursor: pointer; }
    .chip.clickable:hover { border-color: var(--accent); color: var(--accent-2); }
    .chip-list { display: flex; flex-wrap: wrap; gap: 5px; align-items: center; }

    .message { min-height: 18px; font-size: 12.5px; color: var(--muted); }
    .message.bad { color: var(--red); }
    .message.good { color: var(--green); }
    .notice { padding: 10px 13px; border: 1px solid var(--line-2); border-radius: var(--radius-sm); background: var(--panel-2); color: var(--muted); font-size: 12.5px; }
    .notice.warn { border-color: rgba(180, 83, 9, 0.35); background: var(--amber-soft); color: var(--amber); }
    .notice.good { border-color: rgba(21, 128, 61, 0.35); background: var(--green-soft); color: var(--green); }
    .empty { padding: 26px 16px; color: var(--soft); text-align: center; font-size: 13px; }
    .empty.bad { color: var(--red); }

    /* -------------------------------------------------------------- login */
    .login-view { display: grid; place-items: center; min-height: 100vh; padding: 24px; }
    .login-card { width: min(100%, 390px); display: flex; flex-direction: column; gap: 14px; padding: 26px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); box-shadow: var(--shadow); }
    .login-links { display: flex; justify-content: center; gap: 14px; font-size: 12px; flex-wrap: wrap; }
    .login-foot { display: flex; align-items: center; justify-content: space-between; padding-top: 12px; border-top: 1px solid var(--line); }
    .lang-switch { display: inline-flex; gap: 2px; padding: 2px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg-2); }
    .lang-switch button { padding: 3px 9px; border-radius: var(--radius-xs); color: var(--muted); font-size: 12px; font-weight: 500; }
    .lang-switch button.active { background: var(--panel); color: var(--ink); font-weight: 600; box-shadow: 0 1px 2px rgba(0,0,0,0.06); }

    /* -------------------------------------------------------------- shell */
    .brand { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .brand strong { font-size: 13.5px; margin-right: 6px; }
    .brand > div > span { color: var(--soft); font-size: 12px; }
    .brand-mark { display: grid; place-items: center; flex: none; width: 30px; height: 30px; border-radius: 5px; overflow: hidden; background: var(--ink); color: var(--panel); font-weight: 700; font-size: 12px; }
    .login-card .brand-mark { width: 38px; height: 38px; border-radius: var(--radius-sm); font-size: 14px; }
    .brand-mark img { width: 100%; height: 100%; object-fit: cover; display: block; }
    .brand-mark span { display: grid; place-items: center; width: 100%; height: 100%; padding: 0 3px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }

    .topbar { position: sticky; top: 0; z-index: 30; display: flex; align-items: center; justify-content: space-between; gap: 12px; height: var(--topbar); padding: 0 18px; border-bottom: 1px solid var(--line); background: var(--panel); }
    .topbar-actions { display: flex; align-items: center; gap: 6px; flex-wrap: wrap; justify-content: flex-end; }

    .tabs { position: sticky; top: var(--topbar); z-index: 25; display: flex; gap: 2px; padding: 0 18px; border-bottom: 1px solid var(--line); background: var(--panel); overflow-x: auto; scrollbar-width: none; }
    .tab { position: relative; flex: none; display: inline-flex; align-items: center; gap: 7px; padding: 10px 13px; color: var(--muted); font-size: 13px; font-weight: 500; white-space: nowrap; }
    .tab:hover { color: var(--ink); }
    .tab.active, .tab[aria-selected="true"] { color: var(--ink); }
    .tab.active::after, .tab[aria-selected="true"]::after { content: ""; position: absolute; inset: auto 0 0; border-block-end: 2px solid var(--accent); }
    .tab svg { flex: none; }

    .content { padding: 18px 18px 56px; }
    .view-root { display: flex; flex-direction: column; gap: 14px; max-width: 1280px; margin: 0 auto; }

    .panel { border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); overflow: hidden; }
    .panel-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 11px 16px; border-bottom: 1px solid var(--line); background: var(--panel-2); flex-wrap: wrap; }
    .panel-body { padding: 14px 16px; }
    .panel-body + .panel-body { border-top: 1px solid var(--line); }
    .split { display: grid; grid-template-columns: minmax(0, 1.35fr) minmax(0, 1fr); gap: 14px; align-items: start; }
    .action-row { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 8px 0; border-bottom: 1px solid var(--line); }
    .grid.two { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px; }
    .grid.three { display: grid; grid-template-columns: repeat(3, minmax(0, 1fr)); gap: 12px; }

    .metric-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(140px, 1fr)); gap: 10px; }
    .metric { display: flex; flex-direction: column; gap: 2px; padding: 11px 13px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); }
    .metric-label { color: var(--muted); font-size: 11.5px; }
    .metric-value { font-size: 20px; font-weight: 600; letter-spacing: -0.02em; }
    .metric-hint { color: var(--soft); font-size: 11px; }

    /* ----------------------------------------------- workshop & relic lab */
    .sub-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(210px, 1fr)); gap: 6px; }
    .sub-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 5px 9px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); font-size: 12.5px; }
    .sub-row.selected { border-color: var(--accent); background: var(--accent-soft); }
    .stepper { display: inline-flex; align-items: center; gap: 4px; }
    .stepper button { width: 22px; height: 22px; border: 1px solid var(--line-2); border-radius: var(--radius-xs); background: var(--panel); font-weight: 600; line-height: 1; }
    .stepper span { min-width: 20px; text-align: center; font-family: var(--mono); font-weight: 600; }
    .supply-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(175px, 1fr)); gap: 8px; }
    .supply-btn { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 8px 11px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); text-align: left; font-size: 12.5px; }
    .supply-btn:hover:not(:disabled) { border-color: var(--accent); background: var(--accent-soft); }
    .supply-btn:disabled { opacity: .45; cursor: not-allowed; }
    .quick-preview { display: flex; align-items: center; gap: 8px; padding: 7px 10px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg); }
    .quick-preview code { flex: 1; min-width: 0; color: var(--accent-2); overflow-wrap: anywhere; }
    .danger-card { border-color: rgba(185, 28, 28, 0.38); }

    /* ------------------------------------------------------------- picker */
    .picker { position: relative; }
    .picker-list { position: absolute; z-index: 20; left: 0; right: 0; top: calc(100% + 4px); max-height: 240px; overflow: auto; border: 1px solid var(--line-2); border-radius: var(--radius-sm); background: var(--panel); box-shadow: var(--shadow); }
    .picker-item { display: grid; grid-template-columns: 78px 1fr; gap: 10px; width: 100%; padding: 6px 10px; border-bottom: 1px solid var(--line); text-align: left; color: var(--ink); font-size: 12.5px; }
    .picker-item:last-child { border-bottom: 0; }
    .picker-item:hover, .picker-item.active { background: var(--accent-soft); }
    .picker-item .id { color: var(--accent-2); font-family: var(--mono); }
    .picker-item .name { overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }

    /* ------------------------------------------------------------ console */
    .console-output { height: min(50vh, 440px); padding: 10px 12px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg); overflow: auto; font-family: var(--mono); font-size: 12px; }
    .console-entry { padding: 7px 0; border-bottom: 1px dashed var(--line); }
    .console-entry:last-child { border-bottom: 0; }
    .console-entry.bad .console-result { color: var(--red); }
    .console-line { display: flex; align-items: center; gap: 7px; flex-wrap: wrap; }
    .console-time { color: var(--soft); }
    .console-prompt { color: var(--green); font-weight: 700; font-family: var(--mono); }
    .console-command { color: var(--ink); font-weight: 600; overflow-wrap: anywhere; }
    .console-result { margin-top: 3px; color: var(--muted); }
    .console-form { position: relative; display: flex; align-items: center; gap: 8px; }
    .console-form input { font-family: var(--mono); }
    .console-hint { display: flex; gap: 8px; align-items: baseline; flex-wrap: wrap; min-height: 18px; padding: 0 2px; color: var(--soft); font-size: 12px; }
    .console-hint .sig { color: var(--accent-2); font-family: var(--mono); }
    .console-hint .arg-active { padding: 0 4px; border-radius: 3px; background: var(--accent-soft); color: var(--accent-2); font-weight: 600; }

    .suggest { position: absolute; z-index: 22; left: 20px; right: 84px; bottom: calc(100% + 6px); max-height: 240px; overflow: auto; border: 1px solid var(--line-2); border-radius: var(--radius-sm); background: var(--panel); box-shadow: var(--shadow); }
    .suggest-item { display: grid; grid-template-columns: minmax(104px, auto) 1fr auto; gap: 10px; align-items: center; width: 100%; padding: 6px 10px; border-bottom: 1px solid var(--line); text-align: left; color: var(--ink); font-size: 12px; }
    .suggest-item:last-child { border-bottom: 0; }
    .suggest-item.active { background: var(--accent-soft); }
    .suggest-item .label { color: var(--accent-2); font-family: var(--mono); font-weight: 600; }
    .suggest-item .desc { color: var(--muted); overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }

    /* ---------------------------------------------------------- reference */
    .catalog-list { max-height: 440px; overflow: auto; border: 1px solid var(--line); border-radius: var(--radius-sm); }
    .catalog-item { display: grid; grid-template-columns: 104px 1fr auto; align-items: center; gap: 10px; width: 100%; padding: 8px 11px; border-bottom: 1px solid var(--line); text-align: left; color: var(--ink); }
    .catalog-item:last-child { border-bottom: 0; }
    .catalog-item:hover { background: var(--panel-2); }
    .catalog-item.active { background: var(--accent-soft); }
    .catalog-item.locked { opacity: .55; }
    .catalog-item .muted { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .command-detail { display: flex; flex-direction: column; gap: 10px; }
    .usage { padding: 8px 10px; border-radius: var(--radius-xs); background: var(--bg); color: var(--muted); font-size: 12px; }
    .usage-line { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 6px 9px; border: 1px solid var(--line); border-radius: var(--radius-xs); background: var(--panel-2); }
    .usage-line code { flex: 1; min-width: 0; overflow-wrap: anywhere; }
    .kv-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(180px, 1fr)); gap: 6px 18px; }
    .kv { display: flex; justify-content: space-between; gap: 10px; padding: 6px 0; border-bottom: 1px solid var(--line); font-size: 12.5px; }
    .kv span { color: var(--muted); }

    /* ----------------------------------------------------------- tables */
    .toolbar { display: flex; gap: 8px; align-items: center; padding: 10px 14px; border-bottom: 1px solid var(--line); background: var(--panel-2); flex-wrap: wrap; }
    .toolbar select { width: auto; min-width: 124px; }
    .toolbar input[type=search] { flex: 1; min-width: 170px; }
    .table-wrap { overflow: auto; max-height: 58vh; container-type: inline-size; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; font-size: 12.5px; }
    th, td { padding: 8px 12px; text-align: left; border-bottom: 1px solid var(--line); vertical-align: middle; }
    thead { position: sticky; inset-block-start: 0; z-index: 2; }
    th { background: var(--panel-2); color: var(--soft); font-size: 11px; font-weight: 600; letter-spacing: .04em; text-transform: uppercase; white-space: nowrap; }
    tbody tr:last-child td { border-bottom: 0; }
    tbody tr:hover { background: var(--panel-2); }
    .w-id { width: 110px; }
    .w-actions { width: 1%; white-space: nowrap; text-align: right; }
    .row-actions { display: flex; gap: 5px; justify-content: flex-end; white-space: nowrap; }
    .handbook-text { max-height: 58vh; overflow: auto; padding: 12px 16px; color: var(--muted); font-size: 12px; }

    /* ------------------------------------------------------------- toasts */
    .toast-host { position: fixed; right: 16px; bottom: 16px; z-index: 60; display: flex; flex-direction: column; gap: 6px; max-width: min(380px, calc(100vw - 32px)); }
    .toast { padding: 9px 12px; border: 1px solid var(--line-2); border-radius: var(--radius-sm); background: var(--panel); color: var(--ink); font-size: 12.5px; box-shadow: var(--shadow); opacity: 0; transform: translateY(6px); transition: opacity .16s ease, transform .16s ease; cursor: pointer; overflow-wrap: anywhere; }
    .toast.show { opacity: 1; transform: none; }
    .toast.good { border-left: 3px solid var(--green); }
    .toast.bad { border-left: 3px solid var(--red); color: var(--red); }

    /* ----------------------------------------------------- native <dialog> */
    dialog.modal {
      width: min(calc(100vw - 32px), 430px);
      padding: 20px;
      border: 1px solid var(--line-2);
      border-radius: var(--radius);
      background: var(--panel);
      color: var(--ink);
      box-shadow: var(--shadow);
    }
    dialog.modal[open] { display: flex; flex-direction: column; gap: 14px; }
    dialog.modal:modal { overscroll-behavior: contain; }
    dialog.modal::backdrop { background: rgba(9, 13, 22, 0.45); overflow: hidden; overscroll-behavior: contain; }
    dialog.modal h1 { font-size: 15px; font-weight: 600; }
    .modal-message { max-height: 45vh; overflow-y: auto; color: var(--muted); font-size: 13px; white-space: pre-wrap; overflow-wrap: anywhere; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 8px; }

    /* -------------------------------------------------------- responsive */
    @media (max-width: 1060px) {
      .split { grid-template-columns: minmax(0, 1fr); }
      .grid.three { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    }
    @media (max-width: 760px) {
      .topbar { height: auto; padding: 8px 12px; flex-wrap: wrap; }
      .tabs { top: 0; position: static; padding: 0 12px; }
      .content { padding: 14px 12px 52px; }
      .grid.two, .grid.three { grid-template-columns: minmax(0, 1fr); }
      .suggest { left: 0; right: 0; }
      .topbar .brand > div > span { display: none; }
    }
    @media (max-width: 820px) {
      input, select, textarea { font-size: 16px; }
    }
""";
    }
}
