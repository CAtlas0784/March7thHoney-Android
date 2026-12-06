namespace March7thHoney.WebServer.Pages;

public static class AdminPageStyles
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
      --purple-l: #6d28d9; --purple-d: #a371f7;
      --cyan-l: #0e7490; --cyan-d: #39c5cf;

      --bg: var(--bg-l);
      --bg-2: var(--bg-2-l);
      --panel: var(--panel-l);
      --panel-2: var(--panel-2-l);
      --panel-3: var(--panel-3-l);
      --line: var(--line-l);
      --line-2: var(--line-2-l);
      --ink: var(--ink-l);
      --muted: var(--muted-l);
      --soft: var(--soft-l);
      --accent: var(--accent-l);
      --accent-2: var(--accent-2-l);
      --accent-soft: var(--accent-soft-l);
      --green: var(--green-l);
      --green-soft: var(--green-soft-l);
      --amber: var(--amber-l);
      --amber-soft: var(--amber-soft-l);
      --red: var(--red-l);
      --red-soft: var(--red-soft-l);
      --purple: var(--purple-l);
      --cyan: var(--cyan-l);
      --shadow: 0 8px 24px rgba(15, 23, 42, 0.08);
      --scroll-thumb: #9aa3b2;
      --scroll-track: transparent;

      --radius: 8px;
      --radius-sm: 6px;
      --radius-xs: 4px;
      --topbar: 52px;
      --sidebar: 216px;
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
        --purple: var(--purple-d); --cyan: var(--cyan-d);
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
        --purple: var(--purple-d); --cyan: var(--cyan-d);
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
        --purple: var(--purple-l); --cyan: var(--cyan-l);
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
        --purple: light-dark(var(--purple-l), var(--purple-d));
        --cyan: light-dark(var(--cyan-l), var(--cyan-d));
        --scroll-thumb: light-dark(#9aa3b2, #4b5565);
      }

      accent-color: var(--accent);
      scrollbar-color: var(--scroll-thumb) var(--scroll-track);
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
    h1, h2, h3, h4 { margin: 0; font-weight: 600; letter-spacing: -0.01em; }
    h1 { font-size: 19px; }
    h2 { font-size: 18px; }
    h3 { font-size: 14px; }
    p { margin: 0; }
    code, pre, .mono { font-family: var(--mono); font-size: 12px; font-variant-numeric: tabular-nums; }
    pre { margin: 0; white-space: pre-wrap; overflow-wrap: anywhere; }
    .hidden { display: none !important; }
    .muted { color: var(--muted); }
    .small { font-size: 12px; }
    .bad-text { color: var(--red); }
    .pre-wrap { white-space: pre-wrap; }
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

    /* Theme icon display */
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
    input[type="checkbox"], input[type="radio"] { width: 15px; height: 15px; min-height: 0; padding: 0; accent-color: var(--accent); }
    input[type="color"] { width: 42px; padding: 2px; cursor: pointer; }
    input.compact { min-height: 30px; padding: 4px 8px; font-size: 12px; }
    textarea { min-height: 88px; resize: vertical; line-height: 1.45; }
    select {
      appearance: none;
      padding-right: 28px;
      background-image: linear-gradient(45deg, transparent 50%, var(--muted) 50%), linear-gradient(135deg, var(--muted) 50%, transparent 50%);
      background-position: calc(100% - 14px) 14px, calc(100% - 9px) 14px;
      background-size: 5px 5px;
      background-repeat: no-repeat;
    }
    select.inline-select { width: auto; min-width: 112px; }
    input:focus, select:focus, textarea:focus { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
    input:disabled, select:disabled, textarea:disabled { opacity: .55; cursor: not-allowed; background: var(--bg-2); }
    input::placeholder, textarea::placeholder { color: var(--soft); }
    datalist { display: none; }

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
    .btn.danger { background: transparent; border-color: rgba(185, 28, 28, 0.45); color: var(--red); }
    .btn.danger:hover:not(:disabled) { background: var(--red-soft); border-color: var(--red); }
    .btn.success { background: var(--green); border-color: var(--green); color: #fff; }
    .btn.ghost { background: transparent; border-color: var(--line); color: var(--muted); }
    .btn.ghost:hover:not(:disabled) { color: var(--ink); background: var(--panel-2); border-color: var(--line-2); }
    .btn.small { min-height: 28px; padding: 0 9px; font-size: 12px; }
    .btn.block { width: 100%; }
    .btn.busy { position: relative; color: transparent !important; }
    .btn.busy::after {
      content: "";
      position: absolute;
      width: 13px; height: 13px;
      border: 2px solid rgba(150, 150, 150, 0.35);
      border-top-color: currentColor;
      border-radius: 50%;
      animation: spin .65s linear infinite;
    }
    .btn.primary.busy::after { border-color: rgba(255, 255, 255, 0.35); border-top-color: #fff; }
    @keyframes spin { to { transform: rotate(360deg); } }
    .link-button { padding: 0; color: var(--accent-2); font-size: 12.5px; text-align: left; }
    .link-button:hover { text-decoration: underline; }
    .icon-btn { display: inline-grid; place-items: center; width: 32px; height: 32px; border: 1px solid transparent; border-radius: var(--radius-sm); color: var(--muted); }
    .icon-btn:hover { background: var(--panel-3); color: var(--ink); }
    .mobile-only { display: none; }

    .segmented { display: inline-flex; padding: 2px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg-2); gap: 2px; flex-wrap: wrap; }
    .segmented :is(button, a) { min-height: 27px; padding: 0 10px; border-radius: var(--radius-xs); color: var(--muted); font-weight: 500; font-size: 12px; }
    .segmented :is(button, a).active { background: var(--panel); color: var(--ink); box-shadow: 0 1px 2px rgba(0, 0, 0, 0.08); }
    .segmented :is(button, a):hover:not(.active) { color: var(--ink); }

    .switch { display: inline-flex; align-items: center; gap: 8px; cursor: pointer; user-select: none; color: var(--ink); font-size: 13px; }
    .switch input { position: absolute; opacity: 0; width: 0; height: 0; }
    .switch-track { position: relative; width: 36px; height: 20px; flex: 0 0 36px; border-radius: 20px; background: var(--line-2); transition: background .14s ease; }
    .switch-track::after { content: ""; position: absolute; top: 2px; left: 2px; width: 16px; height: 16px; border-radius: 50%; background: #fff; transition: transform .14s ease; }
    .switch input:checked + .switch-track { background: var(--accent); }
    .switch input:checked + .switch-track::after { transform: translateX(16px); }
    .switch input:focus-visible + .switch-track { box-shadow: 0 0 0 3px var(--accent-soft); }
    .switch input:disabled + .switch-track { opacity: .5; }
    .switch-label { color: var(--muted); }

    .chip {
      display: inline-flex;
      align-items: center;
      gap: 4px;
      min-height: 20px;
      padding: 1px 7px;
      border: 1px solid var(--line);
      border-radius: var(--radius-xs);
      background: var(--panel-2);
      color: var(--ink);
      font-size: 11.5px;
      font-weight: 500;
      line-height: 1.3;
      white-space: nowrap;
      text-decoration: none;
    }
    .chip.good { background: var(--green-soft); border-color: transparent; color: var(--green); }
    .chip.warn { background: var(--amber-soft); border-color: transparent; color: var(--amber); }
    .chip.bad { background: var(--red-soft); border-color: transparent; color: var(--red); }
    .chip.accent { background: var(--accent-soft); border-color: transparent; color: var(--accent-2); }
    .chip.subtle { background: transparent; border-color: var(--line); color: var(--muted); }
    .chip.clickable { cursor: pointer; }
    .chip.clickable:hover { border-color: var(--accent); color: var(--accent-2); }
    .chip.removable { padding-right: 3px; }
    .chip-remove { display: inline-grid; place-items: center; width: 16px; height: 16px; border-radius: 3px; color: var(--muted); font-size: 13px; line-height: 1; }
    .chip-remove:hover { background: var(--red-soft); color: var(--red); }
    .chip-list { display: inline-flex; flex-wrap: wrap; gap: 5px; align-items: center; }

    /* ------------------------------------------------------------- login */
    .login-view { min-height: 100vh; display: grid; place-items: center; padding: 24px; background: var(--bg); }
    .login-card { width: min(100%, 380px); padding: 26px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); box-shadow: var(--shadow); }
    .login-brand { display: flex; align-items: center; gap: 12px; margin-bottom: 20px; }
    .brand-mark { display: grid; place-items: center; width: 38px; height: 38px; flex: 0 0 38px; border-radius: var(--radius-sm); overflow: hidden; background: var(--ink); color: var(--panel); font-weight: 700; font-size: 14px; letter-spacing: 0.02em; }
    .brand-mark img { width: 100%; height: 100%; object-fit: cover; display: block; }
    .brand-mark span { display: grid; place-items: center; width: 100%; height: 100%; padding: 0 3px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .login-card .message { min-height: 18px; color: var(--muted); font-size: 12.5px; }
    .login-card .message.bad { color: var(--red); }
    .login-card .message.good { color: var(--green); }
    .login-foot { display: flex; align-items: center; justify-content: space-between; margin-top: 16px; padding-top: 14px; border-top: 1px solid var(--line); }
    .lang-switch { display: inline-flex; gap: 2px; padding: 2px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg-2); }
    .lang-switch button { padding: 3px 9px; border-radius: var(--radius-xs); color: var(--muted); font-size: 12px; font-weight: 500; }
    .lang-switch button.active { background: var(--panel); color: var(--ink); font-weight: 600; box-shadow: 0 1px 2px rgba(0,0,0,0.06); }
    .lang-switch button:hover { color: var(--ink); }

    /* ------------------------------------------------------------- shell */
    .app { display: flex; flex-direction: column; min-height: 100vh; }
    .topbar {
      position: sticky; top: 0; z-index: 30;
      display: flex; align-items: center; gap: 12px;
      height: var(--topbar); padding: 0 16px;
      background: var(--panel);
      border-bottom: 1px solid var(--line);
    }
    .topbar .brand { display: flex; align-items: center; gap: 10px; min-width: 0; }
    .topbar .brand .brand-mark { width: 28px; height: 28px; flex-basis: 28px; border-radius: 5px; font-size: 12px; }
    .topbar .brand strong { display: inline; font-size: 13.5px; margin-right: 8px; }
    .topbar .brand > div > span { display: inline; color: var(--soft); font-size: 12px; }
    .topbar-actions { display: flex; align-items: center; gap: 6px; margin-left: auto; }
    .layout { display: flex; flex: 1; min-height: 0; }
    .sidebar {
      position: sticky; top: var(--topbar);
      width: var(--sidebar); flex: 0 0 var(--sidebar);
      height: calc(100vh - var(--topbar));
      display: flex; flex-direction: column;
      padding: 12px 10px;
      border-right: 1px solid var(--line);
      background: var(--panel);
      overflow-y: auto;
    }
    .nav-group { margin-bottom: 14px; }
    .nav-group-title { margin: 0 0 4px 10px; color: var(--soft); font-size: 11px; font-weight: 600; letter-spacing: 0.05em; text-transform: uppercase; }
    .nav-item { display: flex; align-items: center; gap: 9px; padding: 7px 10px; border-radius: var(--radius-sm); color: var(--muted); text-decoration: none; transition: background .1s ease, color .1s ease; }
    .nav-item:hover { background: var(--panel-2); color: var(--ink); text-decoration: none; }
    .nav-item.active { background: var(--accent-soft); color: var(--accent-2); font-weight: 600; }
    .nav-icon { display: grid; place-items: center; width: 17px; height: 17px; flex: 0 0 17px; }
    .nav-icon svg { width: 16px; height: 16px; fill: none; stroke: currentColor; stroke-width: 1.65; stroke-linecap: round; stroke-linejoin: round; }
    .nav-label { flex: 1; min-width: 0; font-size: 13px; white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .sidebar-foot { margin-top: auto; padding: 10px; color: var(--soft); font-size: 11.5px; line-height: 1.6; border-top: 1px solid var(--line); }
    .sidebar-foot strong { color: var(--muted); font-weight: 500; }
    .content { flex: 1; min-width: 0; padding: 20px 24px 56px; max-width: 1520px; }
    .module-head { display: flex; align-items: center; justify-content: space-between; gap: 14px; margin-bottom: 16px; flex-wrap: wrap; }
    .module-actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .module-root { display: flex; flex-direction: column; gap: 16px; }

    /* ------------------------------------------------------------ panels */
    .panel { border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); min-width: 0; }
    .panel-head { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 11px 16px; border-bottom: 1px solid var(--line); background: var(--panel-2); border-radius: var(--radius) var(--radius) 0 0; flex-wrap: wrap; }
    .panel-body { padding: 14px 16px; }
    .panel-body + .panel-body { border-top: 1px solid var(--line); }
    .grid { display: grid; gap: 16px; }
    .grid.two { grid-template-columns: repeat(2, minmax(0, 1fr)); }
    .grid.three { grid-template-columns: repeat(3, minmax(0, 1fr)); }
    .split { display: grid; grid-template-columns: minmax(0, 1.4fr) minmax(0, 1fr); gap: 16px; align-items: start; }
    .console-split { grid-template-columns: minmax(0, 1.4fr) minmax(0, 1fr); }
    .stack { display: flex; flex-direction: column; gap: 12px; }
    .row { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .space-between { justify-content: space-between; }
    .section-title { margin-top: 4px; color: var(--soft); font-size: 11.5px; font-weight: 600; letter-spacing: 0.05em; text-transform: uppercase; }
    .empty { padding: 28px 16px; color: var(--soft); text-align: center; font-size: 13px; }
    .empty.bad { color: var(--red); }
    .notice { padding: 10px 13px; border: 1px solid var(--line-2); border-radius: var(--radius-sm); background: var(--panel-2); font-size: 12.5px; }
    .notice.good { border-color: rgba(21, 128, 61, 0.35); background: var(--green-soft); color: var(--green); }
    .notice.warn { border-color: rgba(180, 83, 9, 0.35); background: var(--amber-soft); color: var(--amber); }
    .notice.bad { border-color: rgba(185, 28, 28, 0.35); background: var(--red-soft); color: var(--red); }
    .error-list { margin: 8px 0 0; padding-left: 18px; color: var(--muted); }
    .key-notice { display: flex; align-items: center; justify-content: space-between; gap: 16px; flex-wrap: wrap; }
    .key-value { display: block; margin-top: 8px; padding: 7px 10px; border: 1px solid var(--line); border-radius: var(--radius-xs); background: var(--bg); font-size: 13px; user-select: all; }

    .metric-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(145px, 1fr)); gap: 10px; }
    .metric-grid.compact { grid-template-columns: repeat(auto-fit, minmax(115px, 1fr)); }
    .metric { display: flex; flex-direction: column; gap: 2px; padding: 12px 14px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); }
    .metric-label { color: var(--muted); font-size: 12px; }
    .metric-value { font-size: 22px; font-weight: 600; letter-spacing: -0.02em; }
    .metric-hint { color: var(--soft); font-size: 11px; }
    .metric.good .metric-value { color: var(--green); }
    .metric.warn .metric-value { color: var(--amber); }
    .metric.bad .metric-value { color: var(--red); }

    .kv-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(220px, 1fr)); gap: 4px 22px; }
    .kv { display: flex; justify-content: space-between; gap: 12px; padding: 6px 0; border-bottom: 1px solid var(--line); font-size: 12.5px; }
    .kv-label { color: var(--muted); flex: 0 0 auto; }
    .kv-value { text-align: right; overflow-wrap: anywhere; }
    .bar-label { display: flex; justify-content: space-between; margin-bottom: 5px; color: var(--muted); font-size: 12px; }
    .bar { height: 6px; border-radius: 3px; background: var(--bg-2); overflow: hidden; }
    .bar-fill { height: 100%; border-radius: 3px; background: var(--green); transition: width .25s ease; }
    .bar-fill.warn { background: var(--amber); }
    .bar-fill.bad { background: var(--red); }
    .bar-fill.accent { background: var(--accent); }
    .bar-row { display: grid; grid-template-columns: 120px 1fr 56px; align-items: center; gap: 12px; font-size: 12.5px; }
    .bar-row-label { color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .bar-row-value { text-align: right; font-weight: 600; }
    #risk-body { display: grid; gap: 14px; }
    #risk-locate input { width: 10em; }
    .risk-group-section { padding: 14px 16px; }
    .risk-group-section h4 { font-size: 14px; margin: 0 0 10px; }
    .risk-group-list { display: grid; gap: 6px; }
    .risk-group-card { display: flex; align-items: center; gap: 16px; flex-wrap: wrap; padding: 12px 14px; border: 1px solid var(--line); border-radius: var(--radius-sm); color: var(--ink); text-decoration: none; }
    .risk-group-card:hover, .risk-group-card:focus-visible { background: var(--panel-2); border-color: var(--accent); }
    .risk-group-card > div { display: grid; gap: 3px; min-width: 0; flex: 1 1 220px; }
    .risk-group-meta { font-size: 12px; color: var(--muted); }
    .risk-open { color: var(--accent); font-size: 12px; font-weight: 600; }
    .segmented a { display: inline-flex; align-items: center; text-decoration: none; }
    .graph-meta { display: flex; align-items: center; flex-wrap: wrap; gap: 8px 16px; padding: 10px 16px; font-size: 12px; }
    .risk-canvas { overflow: auto; background-color: var(--panel-2); background-image: radial-gradient(var(--line) 1px, transparent 1px); background-size: 16px 16px; border-block: 1px solid var(--line); }
    .risk-canvas svg { display: block; margin: auto; width: min(100%, 860px); min-width: 460px; height: auto; font: 600 13px var(--font); fill: var(--ink); }
    .graph-axis, .graph-id { fill: var(--muted); font: 12px var(--font); }
    .graph-source rect, .graph-member rect { fill: var(--panel); stroke: var(--line-2); }
    .graph-source circle { fill: var(--cyan); }
    .graph-member circle { fill: var(--accent); }
    .graph-edge { fill: none; stroke: var(--line-2); stroke-width: 1.8; }
    .graph-edge.selected, .graph-member:is(.selected, :hover, :focus) rect { stroke: var(--accent); stroke-width: 2.2; }
    .graph-member:is(.selected, :hover, :focus) rect { fill: var(--panel-3); }
    .evidence-steps { display: flex; flex-wrap: wrap; gap: 6px; padding: 0; list-style: none; }
    .evidence-steps li { color: var(--muted); border-bottom: 3px solid var(--line); padding: 5px 9px; }
    .evidence-steps .current { font-weight: 700; color: var(--accent); border-color: currentColor; }
    .switch-row, .action-row { display: flex; align-items: center; justify-content: space-between; gap: 14px; padding: 9px 0; border-bottom: 1px solid var(--line); }
    .switch-row:last-child, .action-row:last-child { border-bottom: 0; }
    .danger-card { display: flex; align-items: center; justify-content: space-between; gap: 16px; padding: 12px 14px; border: 1px solid rgba(185, 28, 28, 0.35); border-radius: var(--radius-sm); background: var(--red-soft); }
    .danger-zone { border-color: rgba(185, 28, 28, 0.45); }

    /* ------------------------------------------------------------ tables */
    .table-wrap { overflow: auto; max-height: 620px; container-type: inline-size; }
    .table-wrap.short { max-height: 360px; }
    table { width: 100%; border-collapse: separate; border-spacing: 0; }
    th, td { padding: 8px 12px; border-bottom: 1px solid var(--line); text-align: left; vertical-align: middle; font-size: 12.5px; }
    thead { position: sticky; inset-block-start: 0; z-index: 2; }
    th { background: var(--panel-2); color: var(--soft); font-size: 11px; font-weight: 600; letter-spacing: 0.04em; text-transform: uppercase; white-space: nowrap; }
    tbody tr:last-child td { border-bottom: 0; }
    tbody tr.clickable { cursor: pointer; }
    tbody tr.clickable:hover { background: var(--panel-2); }
    tbody tr.selected { background: var(--accent-soft); }
    tbody tr.selected td:first-child { box-shadow: inset 3px 0 0 var(--accent); }
    tbody tr.dirty { background: var(--amber-soft); }
    tbody tr.row-bad { background: var(--red-soft); }
    td.row-actions { text-align: right; white-space: nowrap; }
    td.row-actions .btn + .btn { margin-left: 4px; }
    .w-xs { width: 40px; }
    .w-sm { width: 76px; }
    .w-uid { width: 88px; }
    .w-md { width: 140px; }
    .w-lg { width: 200px; }
    .w-actions { width: 1%; }
    .table-meta { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 8px 16px; border-bottom: 1px solid var(--line); flex-wrap: wrap; font-size: 12px; }
    .pager { display: flex; align-items: center; gap: 6px; }
    .toolbar { display: flex; align-items: center; gap: 8px; padding: 10px 14px; border-bottom: 1px solid var(--line); flex-wrap: wrap; }
    .toolbar input[type="search"] { flex: 1 1 180px; min-width: 150px; }
    .toolbar select { width: auto; min-width: 136px; }
    .toolbar .btn { flex: 0 0 auto; }
    .hotfix-table input { min-width: 170px; }
    .attachments input { min-width: 60px; }

    /* ------------------------------------------------------------- forms */
    .form-grid { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: 12px 14px; }
    .form-grid .wide, .form-grid .actions { grid-column: 1 / -1; }
    .field { display: flex; flex-direction: column; gap: 5px; min-width: 0; }
    .field > span { color: var(--muted); font-size: 12px; font-weight: 500; }
    .field.compact { gap: 3px; }
    .field.grow { flex: 1; }
    .input-row { display: flex; align-items: center; gap: 6px; }
    .input-row > input, .input-row > select { flex: 1; }
    .input-row .btn { flex: 0 0 auto; }
    .field-error { color: var(--red); font-size: 12px; }
    .actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .tabs { display: flex; gap: 2px; padding: 0 12px; border-bottom: 1px solid var(--line); overflow-x: auto; scrollbar-width: none; }
    .tab { position: relative; flex: none; padding: 9px 12px; color: var(--muted); font-size: 12.5px; font-weight: 500; white-space: nowrap; }
    .tab:hover { color: var(--ink); }
    .tab.active, .tab[aria-selected="true"] { color: var(--ink); }
    .tab.active::after, .tab[aria-selected="true"]::after { content: ""; position: absolute; inset: auto 0 0; border-block-end: 2px solid var(--accent); }
    .tab.tab-danger.active, .tab.tab-danger[aria-selected="true"] { color: var(--red); }
    .tab.tab-danger.active::after, .tab.tab-danger[aria-selected="true"]::after { border-block-end-color: var(--red); }
    .panel.editor { position: sticky; top: calc(var(--topbar) + 14px); }

    /* ------------------------------------------------------- risk center */
    .score-pill { display: inline-flex; align-items: center; justify-content: center; min-width: 36px; padding: 2px 7px; border-radius: var(--radius-xs); font-family: var(--mono); font-size: 12px; font-weight: 700; }
    .score-pill.low { background: var(--bg-2); color: var(--muted); }
    .score-pill.medium { background: var(--amber-soft); color: var(--amber); }
    .score-pill.high, .score-pill.critical { background: var(--red-soft); color: var(--red); }
    .score-pill.whitelisted { background: var(--green-soft); color: var(--green); }
    .factor-list { display: flex; flex-direction: column; gap: 6px; }
    .factor-item { display: flex; align-items: center; justify-content: space-between; gap: 10px; padding: 7px 10px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); font-size: 12.5px; }
    .cluster-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(330px, 1fr)); gap: 12px; }
    .cluster-card { display: flex; flex-direction: column; gap: 10px; padding: 13px 15px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); }
    .cluster-card.high { border-color: rgba(185, 28, 28, 0.4); }
    .policy-bar { display: flex; align-items: center; justify-content: space-between; gap: 12px; padding: 10px 14px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); flex-wrap: wrap; }

    /* ---------------------------------------------------------- settings */
    .settings-layout { display: grid; grid-template-columns: 200px minmax(0, 1fr); gap: 16px; align-items: start; }
    .settings-nav { position: sticky; top: calc(var(--topbar) + 14px); display: flex; flex-direction: column; gap: 2px; padding: 6px; border: 1px solid var(--line); border-radius: var(--radius); background: var(--panel); }
    .settings-nav-item { display: flex; align-items: center; justify-content: space-between; padding: 7px 10px; border-radius: var(--radius-sm); color: var(--muted); font-weight: 500; text-align: left; }
    .settings-nav-item:hover { background: var(--panel-2); color: var(--ink); }
    .settings-nav-item.active { background: var(--accent-soft); color: var(--accent-2); font-weight: 600; }
    .settings-nav-item .dot { width: 7px; height: 7px; border-radius: 50%; background: var(--amber); }
    .settings-fields { display: flex; flex-direction: column; }
    .setting { display: grid; grid-template-columns: minmax(0, 1fr) minmax(0, 1.2fr); gap: 8px 20px; padding: 12px 0; border-bottom: 1px solid var(--line); }
    .setting:last-child { border-bottom: 0; }
    .setting.dirty { box-shadow: inset 3px 0 0 var(--amber); padding-left: 10px; }
    .setting.has-error { box-shadow: inset 3px 0 0 var(--red); padding-left: 10px; }
    .setting-label { display: flex; flex-direction: column; gap: 3px; }
    .setting-label strong { font-size: 13px; font-weight: 500; }
    .setting-label .chip { align-self: flex-start; }
    .setting-control { display: flex; flex-direction: column; gap: 5px; }

    /* -------------------------------------------------------------- roles */
    .role-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(300px, 1fr)); gap: 14px; }
    .role-card.dirty { border-color: var(--amber); }

    /* ------------------------------------------------------------ console */
    .console-output { height: 400px; padding: 10px 12px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--bg); overflow: auto; font-family: var(--mono); font-size: 12px; }
    .console-entry { padding: 7px 0; border-bottom: 1px dashed var(--line); }
    .console-entry:last-child { border-bottom: 0; }
    .console-entry.bad .console-result { color: var(--red); }
    .console-line { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; color: var(--accent-2); }
    .console-time { color: var(--soft); }
    .console-prompt { color: var(--green); font-weight: 700; font-family: var(--mono); }
    .console-command { color: var(--ink); font-weight: 600; }
    .console-result { margin-top: 3px; color: var(--muted); }
    #cmd-input { font-family: var(--mono); }
    .catalog-list { max-height: 320px; overflow: auto; border: 1px solid var(--line); border-radius: var(--radius-sm); }
    .catalog-item { display: grid; grid-template-columns: 104px 1fr auto; align-items: center; gap: 10px; width: 100%; padding: 8px 11px; border-bottom: 1px solid var(--line); text-align: left; color: var(--ink); }
    .catalog-item:last-child { border-bottom: 0; }
    .catalog-item:hover { background: var(--panel-2); }
    .catalog-item.active { background: var(--accent-soft); }
    .catalog-item .muted { white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .command-detail { display: flex; flex-direction: column; gap: 8px; padding: 12px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); }
    .usage { padding: 8px 10px; border-radius: var(--radius-xs); background: var(--bg); color: var(--muted); font-size: 12px; }

    /* --------------------------------------------------------------- logs */
    .log-panel .toolbar { gap: 10px; }
    .log-lines { height: calc(100vh - 300px); min-height: 300px; padding: 6px 0; overflow: auto; background: var(--bg); font-family: var(--mono); font-size: 12px; border-radius: 0 0 var(--radius) var(--radius); }
    .log-line { display: grid; grid-template-columns: 72px 48px 124px 1fr; gap: 10px; padding: 2px 12px; line-height: 1.5; }
    .log-line:hover { background: var(--panel); }
    .log-time { color: var(--soft); }
    .log-level { font-weight: 600; }
    .log-module { color: var(--cyan); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .log-message { white-space: pre-wrap; overflow-wrap: anywhere; color: var(--ink); }
    .lvl-INFO .log-level { color: var(--accent-2); }
    .lvl-WARN .log-level, .lvl-WARN .log-message { color: var(--amber); }
    .lvl-ERROR .log-level, .lvl-FATAL .log-level, .lvl-ERROR .log-message, .lvl-FATAL .log-message { color: var(--red); }
    .lvl-DEBUG .log-level { color: var(--purple); }
    .lvl-DEBUG .log-message { color: var(--muted); }
    .segmented button.lvl-INFO.active { color: var(--accent-2); }
    .segmented button.lvl-WARN.active { color: var(--amber); }
    .segmented button.lvl-ERROR.active, .segmented button.lvl-FATAL.active { color: var(--red); }
    .segmented button.lvl-DEBUG.active { color: var(--purple); }

    /* --------------------------------------------------------------- mail */
    .mail-list { display: flex; flex-direction: column; gap: 8px; max-height: 500px; overflow: auto; }
    .mail-item { padding: 10px 12px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); }
    .mail-item.read { opacity: .75; }
    .mail-head { display: flex; align-items: flex-start; justify-content: space-between; gap: 10px; flex-wrap: wrap; }
    .mail-content { margin: 6px 0; color: var(--muted); white-space: pre-wrap; font-size: 12.5px; }
    .finder-list { display: flex; flex-direction: column; max-height: 280px; overflow: auto; border: 1px solid var(--line); border-radius: var(--radius-sm); }
    .finder-item { display: grid; grid-template-columns: 84px 1fr; gap: 10px; padding: 7px 11px; border-bottom: 1px solid var(--line); text-align: left; color: var(--ink); }
    .finder-item:last-child { border-bottom: 0; }
    .finder-item:hover { background: var(--accent-soft); }
    .handbook-text { max-height: 620px; overflow: auto; padding: 12px 16px; color: var(--muted); font-size: 12px; }

    /* ------------------------------------------------------------- toasts */
    .toast-host { position: fixed; right: 16px; bottom: 16px; z-index: 60; display: flex; flex-direction: column; gap: 6px; max-width: min(380px, calc(100vw - 32px)); }
    .toast { padding: 9px 12px; border: 1px solid var(--line-2); border-radius: var(--radius-sm); background: var(--panel); color: var(--ink); font-size: 12.5px; box-shadow: var(--shadow); opacity: 0; transform: translateY(6px); transition: opacity .16s ease, transform .16s ease; cursor: pointer; overflow-wrap: anywhere; }
    .toast.show { opacity: 1; transform: none; }
    .toast.good { border-left: 3px solid var(--green); }
    .toast.bad { border-left: 3px solid var(--red); color: var(--red); }

    /* ----------------------------------------------------- native <dialog> */
    dialog.modal {
      width: min(calc(100vw - 32px), 460px);
      padding: 20px;
      border: 1px solid var(--line-2);
      border-radius: var(--radius);
      background: var(--panel);
      color: var(--ink);
      box-shadow: var(--shadow);
    }
    dialog.modal.wide { width: min(calc(100vw - 32px), 760px); max-height: calc(100vh - 40px); overflow-y: auto; }
    dialog.modal[open] { display: flex; flex-direction: column; gap: 14px; }
    dialog.modal:modal { overscroll-behavior: contain; }
    dialog.modal::backdrop { background: rgba(9, 13, 22, 0.45); overflow: hidden; overscroll-behavior: contain; }
    dialog.modal h1 { font-size: 15px; font-weight: 600; }
    .modal-message { max-height: 45vh; overflow-y: auto; color: var(--muted); font-size: 13px; white-space: pre-wrap; overflow-wrap: anywhere; }
    .modal-actions { display: flex; justify-content: flex-end; gap: 8px; }

    /* ------------------------------------------- handbook picker & workshop */
    .picker { position: relative; width: 100%; }
    .picker-list {
      position: absolute; left: 0; right: 0; top: calc(100% + 4px); z-index: 50;
      max-height: 240px; overflow-y: auto;
      border: 1px solid var(--line-2); border-radius: var(--radius-sm);
      background: var(--panel); box-shadow: var(--shadow);
    }
    .picker-item {
      display: flex; align-items: center; justify-content: space-between; gap: 10px;
      width: 100%; padding: 7px 10px; border-bottom: 1px solid var(--line);
      text-align: left; font-size: 12.5px; color: var(--ink);
    }
    .picker-item:last-child { border-bottom: 0; }
    .picker-item:hover { background: var(--accent-soft); }
    .picker-item .id { font-family: var(--mono); color: var(--accent-2); flex: 0 0 auto; }
    .picker-item .name { flex: 1; min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .sub-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(195px, 1fr)); gap: 6px; }
    .sub-row { display: flex; align-items: center; justify-content: space-between; gap: 8px; padding: 6px 9px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); font-size: 12px; }
    .sub-row.selected { border-color: var(--accent); background: var(--accent-soft); }
    .stepper { display: inline-flex; align-items: center; gap: 6px; font-family: var(--mono); }
    .stepper button { width: 22px; height: 22px; border: 1px solid var(--line-2); border-radius: var(--radius-xs); background: var(--panel); font-weight: 700; }
    .stepper button:hover:not(:disabled) { border-color: var(--accent); color: var(--accent-2); }
    .asset-grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(245px, 1fr)); gap: 10px; }
    .asset-card { display: flex; flex-direction: column; gap: 8px; padding: 11px 13px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); }
    .selection-box { display: grid; grid-template-columns: repeat(auto-fill, minmax(220px, 1fr)); gap: 6px; max-height: 180px; overflow-y: auto; padding: 8px; border: 1px solid var(--line); border-radius: var(--radius-sm); background: var(--panel-2); }
    .check-row { display: flex; align-items: center; gap: 8px; font-size: 12.5px; cursor: pointer; }
    .nav-badge { padding: 1px 6px; border-radius: 10px; background: var(--red-soft); color: var(--red); font-family: var(--mono); font-size: 11px; font-weight: 700; }

    .wrap { overflow-wrap: anywhere; white-space: normal; min-width: 0; }
    #acc-results input[type=checkbox] { width: 15px; height: 15px; cursor: pointer; }
    #block-results td { max-width: 260px; }

    /* -------------------------------------------------------- responsive */
    @media (max-width: 1180px) {
      .split, .console-split { grid-template-columns: minmax(0, 1fr); }
      .panel.editor { position: static; }
      .settings-layout { grid-template-columns: minmax(0, 1fr); }
      .settings-nav { position: static; flex-direction: row; flex-wrap: wrap; }
    }
    @media (max-width: 900px) {
      .mobile-only { display: inline-grid; }
      .grid.two, .grid.three { grid-template-columns: minmax(0, 1fr); }
      .sidebar { position: fixed; left: 0; top: var(--topbar); z-index: 40; transform: translateX(-100%); transition: transform .18s ease; box-shadow: var(--shadow); }
      .sidebar.open { transform: none; }
      .content { padding: 14px 12px 52px; }
      .form-grid { grid-template-columns: minmax(0, 1fr); }
      .setting { grid-template-columns: minmax(0, 1fr); }
      .log-line { grid-template-columns: 68px 46px 1fr; }
      .log-line .log-message { grid-column: 1 / -1; }
      .topbar .brand > div > span, .topbar #clock { display: none; }
      .bar-row { grid-template-columns: 90px 1fr 48px; }
    }
    @media (max-width: 820px) {
      input, select, textarea { font-size: 16px; }
    }
""";
    }
}
