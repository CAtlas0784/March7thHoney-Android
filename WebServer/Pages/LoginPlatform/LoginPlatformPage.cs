using System.Net;
using System.Text.Json;
using March7thHoney.Util;

namespace March7thHoney.WebServer.Pages;

/// <summary>
///     Shared layout, styles and Chinese/English helpers for player-facing /login-platform pages.
/// </summary>
public static class LoginPlatformPage
{
    public static string DisplayName(string serverName)
    {
        return string.IsNullOrWhiteSpace(serverName) ? "March7thHoney" : serverName.Trim();
    }

    /// <summary>Full HTML document. <paramref name="bodyHtml" /> goes inside the card; <paramref name="pageScript" /> runs after the helpers.</summary>
    public static string Wrap(string title, string serverName, string bodyHtml, string pageScript,
        string? pageStrings = null)
    {
        var displayName = DisplayName(serverName);
        var encodedTitle = WebUtility.HtmlEncode($"{title} - {displayName}");
        var serverNameJson = JsonSerializer.Serialize(displayName, WebJsonContext.Default.String);
        var faviconHref = WebUtility.HtmlEncode(
            BrandIcon.FaviconHref(ConfigManager.Config.ServerOption.Auth.RegistrationPageIcon, displayName));

        return $$"""
<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="robots" content="noindex">
  <meta name="color-scheme" content="light dark">
  <link rel="icon" href="{{faviconHref}}">
  <title>{{encodedTitle}}</title>
  <style>
{{Styles()}}
  </style>
</head>
<body>
  <main>
    <section class="card" aria-live="polite">
{{bodyHtml}}
    </section>
    <div class="lang-switch" role="group">
      <button type="button" data-lang="zh-CN">中文</button>
      <button type="button" data-lang="en">English</button>
    </div>
  </main>
  <script>
    window.LP_SERVER_NAME = {{serverNameJson}};
{{PlayerBrowserScript.Helpers}}
{{CommonScript()}}
{{pageStrings ?? ""}}
{{pageScript}}
  </script>
</body>
</html>
""";
    }

    public static string Brand(string iconMarkup, string headingKey, string headingFallback, string serverName)
    {
        return $$"""
      <div class="brand">
        <div class="mark" aria-hidden="true">{{iconMarkup}}</div>
        <div>
          <h1 data-i18n="{{WebUtility.HtmlEncode(headingKey)}}">{{WebUtility.HtmlEncode(headingFallback)}}</h1>
          <p class="subtitle">{{WebUtility.HtmlEncode(DisplayName(serverName))}}</p>
        </div>
      </div>
""";
    }

    public static string RenderIconMarkup(string configuredIcon, string serverName)
    {
        return BrandIcon.RenderMarkup(configuredIcon, DisplayName(serverName));
    }

    private static string Styles()
    {
        return """
    :root {
      color-scheme: light dark;
      --bg-l: #f5f6f8; --bg-d: #0d1117;
      --surface-l: #ffffff; --surface-d: #161b23;
      --field-l: #f9fafb; --field-d: #1c222d;
      --line-l: #e1e5eb; --line-d: #2b3341;
      --line-2-l: #cdd4de; --line-2-d: #3a4456;
      --ink-l: #111827; --ink-d: #e6edf3;
      --muted-l: #4b5563; --muted-d: #9ca3af;
      --soft-l: #6b7280; --soft-d: #6e7681;
      --accent-l: #1d4ed8; --accent-d: #4f86f7;
      --accent-2-l: #1e40af; --accent-2-d: #79a6ff;
      --accent-soft-l: rgba(29, 78, 216, 0.10); --accent-soft-d: rgba(79, 134, 247, 0.16);
      --green-l: #15803d; --green-d: #3fb950;
      --amber-l: #b45309; --amber-d: #d29922;
      --red-l: #b91c1c; --red-d: #f85149;

      --bg: var(--bg-l); --surface: var(--surface-l); --field: var(--field-l);
      --line: var(--line-l); --line-2: var(--line-2-l);
      --ink: var(--ink-l); --muted: var(--muted-l); --soft: var(--soft-l);
      --accent: var(--accent-l); --accent-2: var(--accent-2-l); --accent-soft: var(--accent-soft-l);
      --green: var(--green-l); --amber: var(--amber-l); --red: var(--red-l);
      --shadow: 0 8px 24px rgba(15, 23, 42, 0.07);
      --font: -apple-system, BlinkMacSystemFont, "Segoe UI", "PingFang SC", "Hiragino Sans GB", "Microsoft YaHei", "Noto Sans SC", sans-serif;

      @media (prefers-color-scheme: dark) {
        --bg: var(--bg-d); --surface: var(--surface-d); --field: var(--field-d);
        --line: var(--line-d); --line-2: var(--line-2-d);
        --ink: var(--ink-d); --muted: var(--muted-d); --soft: var(--soft-d);
        --accent: var(--accent-d); --accent-2: var(--accent-2-d); --accent-soft: var(--accent-soft-d);
        --green: var(--green-d); --amber: var(--amber-d); --red: var(--red-d);
        --shadow: 0 12px 32px rgba(0, 0, 0, 0.42);
      }

      @supports (color: light-dark(white, black)) {
        --bg: light-dark(var(--bg-l), var(--bg-d));
        --surface: light-dark(var(--surface-l), var(--surface-d));
        --field: light-dark(var(--field-l), var(--field-d));
        --line: light-dark(var(--line-l), var(--line-d));
        --line-2: light-dark(var(--line-2-l), var(--line-2-d));
        --ink: light-dark(var(--ink-l), var(--ink-d));
        --muted: light-dark(var(--muted-l), var(--muted-d));
        --soft: light-dark(var(--soft-l), var(--soft-d));
        --accent: light-dark(var(--accent-l), var(--accent-d));
        --accent-2: light-dark(var(--accent-2-l), var(--accent-2-d));
        --accent-soft: light-dark(var(--accent-soft-l), var(--accent-soft-d));
        --green: light-dark(var(--green-l), var(--green-d));
        --amber: light-dark(var(--amber-l), var(--amber-d));
        --red: light-dark(var(--red-l), var(--red-d));
      }
    }
    * { box-sizing: border-box; accent-color: var(--accent); }
    body {
      margin: 0;
      min-height: 100vh;
      font-family: var(--font);
      font-size: 14px;
      line-height: 1.5;
      color: var(--ink);
      background: var(--bg);
      -webkit-font-smoothing: antialiased;
    }
    main { min-height: 100vh; display: flex; flex-direction: column; align-items: center; justify-content: center; gap: 14px; padding: 28px 18px; }
    .card { width: min(100%, 420px); padding: 28px; border: 1px solid var(--line); border-radius: 10px; background: var(--surface); box-shadow: var(--shadow); }
    .brand { display: flex; align-items: center; gap: 12px; margin-bottom: 22px; }
    .mark { display: grid; place-items: center; width: 42px; height: 42px; flex: 0 0 42px; border-radius: 8px; overflow: hidden; border: 1px solid var(--line); background: var(--field); }
    .mark span { display: grid; place-items: center; width: 100%; height: 100%; border-radius: 7px; background: var(--accent); color: #fff; font-weight: 700; font-size: 15px; padding: 0 4px; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .mark img { width: 100%; height: 100%; object-fit: contain; display: block; }
    h1 { margin: 0; font-size: 19px; line-height: 1.25; font-weight: 650; letter-spacing: -0.01em; }
    .subtitle { margin: 2px 0 0; color: var(--muted); font-size: 12.5px; }
    form { display: grid; gap: 14px; }
    label { display: grid; gap: 5px; font-size: 12.5px; font-weight: 600; color: var(--muted); }
    .input-row { position: relative; display: flex; align-items: center; }
    input {
      width: 100%;
      min-height: 40px;
      padding: 9px 12px;
      border: 1px solid var(--line-2);
      border-radius: 6px;
      background: var(--field);
      color: var(--ink);
      font: inherit;
      font-size: 14px;
      outline: none;
      transition: border-color .12s ease, box-shadow .12s ease;
    }
    input:focus { border-color: var(--accent); box-shadow: 0 0 0 3px var(--accent-soft); }
    input:disabled { color: var(--muted); cursor: not-allowed; opacity: .7; }
    .remember-device { display: flex; align-items: center; gap: 8px; font-weight: 500; }
    .remember-device input { width: 1rem; min-height: 1rem; padding: 0; margin: 0; }
    .code-row { display: grid; grid-template-columns: minmax(0, 1fr) auto; gap: 8px; margin-top: -8px; }
    .code-row button { min-height: 40px; padding: 0 12px; border: 1px solid var(--line-2); border-radius: 6px; background: var(--surface); color: var(--ink); font: inherit; font-size: 13px; font-weight: 600; cursor: pointer; }
    .code-row button:hover:not(:disabled) { border-color: var(--accent); color: var(--accent); }
    .code-row button:disabled { cursor: not-allowed; opacity: .55; }
    input::placeholder { color: var(--soft); }
    .input-row input { padding-right: 60px; }
    .toggle { position: absolute; right: 6px; padding: 4px 8px; border: 0; border-radius: 5px; background: transparent; color: var(--muted); font: inherit; font-size: 12px; font-weight: 600; cursor: pointer; }
    .toggle:hover { color: var(--ink); background: var(--accent-soft); }
    button.primary {
      min-height: 42px;
      border: 1px solid var(--accent);
      border-radius: 6px;
      background: var(--accent);
      color: #fff;
      font: inherit;
      font-size: 14px;
      font-weight: 600;
      cursor: pointer;
      transition: background .12s ease, border-color .12s ease;
    }
    button.primary:hover:not(:disabled) { background: var(--accent-2); border-color: var(--accent-2); }
    button.primary:disabled { cursor: not-allowed; opacity: .55; }
    .message { min-height: 20px; margin: 0; color: var(--muted); font-size: 13px; line-height: 1.45; }
    .message.success { color: var(--green); }
    .message.error { color: var(--red); }
    .hint { margin: 0; color: var(--soft); font-size: 12px; }
    .strength { display: grid; grid-template-columns: repeat(4, 1fr); gap: 4px; margin-top: 2px; }
    .strength span { height: 4px; border-radius: 3px; background: var(--line); transition: background .15s ease; }
    .strength[data-score="1"] span:nth-child(-n+1) { background: var(--red); }
    .strength[data-score="2"] span:nth-child(-n+2) { background: var(--amber); }
    .strength[data-score="3"] span:nth-child(-n+3) { background: var(--accent); }
    .strength[data-score="4"] span:nth-child(-n+4) { background: var(--green); }
    .result { display: none; margin-top: 18px; padding-top: 16px; border-top: 1px solid var(--line); color: var(--muted); font-size: 13px; line-height: 1.55; }
    .result.show { display: block; }
    .result strong { color: var(--ink); font-size: 15px; }
    .uid-box { display: flex; align-items: center; justify-content: space-between; gap: 12px; margin: 8px 0 12px; padding: 10px 14px; border: 1px solid var(--line-2); border-radius: 6px; background: var(--field); font-variant-numeric: tabular-nums; }
    .uid-box code { font-size: 17px; font-weight: 700; color: var(--ink); }
    .links { display: flex; justify-content: center; gap: 16px; margin-top: 18px; font-size: 13px; flex-wrap: wrap; }
    .links a { color: var(--accent); text-decoration: none; }
    .links a:hover { text-decoration: underline; }
    .status { text-align: center; padding: 8px 0 4px; }
    .status .icon { display: grid; place-items: center; width: 48px; height: 48px; margin: 0 auto 14px; border-radius: 50%; font-size: 22px; font-weight: 700; }
    .status .icon.good { background: rgba(21, 128, 61, 0.14); color: var(--green); }
    .status .icon.bad { background: rgba(185, 28, 28, 0.14); color: var(--red); }
    .status h1 { margin-bottom: 8px; }
    .status p { color: var(--muted); }
    .lang-switch { display: inline-flex; gap: 2px; padding: 3px; border: 1px solid var(--line); border-radius: 6px; background: var(--surface); }
    .lang-switch button { padding: 4px 10px; border: 0; border-radius: 4px; background: transparent; color: var(--muted); font: inherit; font-size: 12px; font-weight: 600; cursor: pointer; }
    .lang-switch button.active { background: var(--accent-soft); color: var(--accent); }
    .lang-switch button:hover { color: var(--ink); }
    .hidden { display: none !important; }
    @media (max-width: 480px) {
      main { padding: 16px 12px; }
      .card { padding: 22px 18px; border-radius: 8px; }
    }
""";
    }

    private static string CommonScript()
    {
        return """
    window.LP = (() => {
      const STORAGE_KEY = "m7-lp-lang";
      const strings = {
        "zh-CN": {
          "lp.register": "创建账号",
          "lp.forgot": "忘记密码",
          "lp.reset": "重置密码",
          "lp.back_register": "注册账号",
          "lp.forgot_link": "忘记密码？",
          "lp.username": "用户名",
          "lp.email": "邮箱",
          "lp.password": "密码",
          "lp.confirm_password": "确认密码",
          "lp.new_password": "新密码",
          "lp.show": "显示",
          "lp.hide": "隐藏",
          "lp.request_failed": "请求失败，请稍后再试。",
          "lp.password_min": "密码至少需要 {min} 个字符。",
          "lp.password_mismatch": "两次输入的密码不一致。",
          "lp.strength.weak": "密码强度：弱",
          "lp.strength.fair": "密码强度：一般",
          "lp.strength.good": "密码强度：良好",
          "lp.strength.strong": "密码强度：强"
        },
        "en": {
          "lp.register": "Create account",
          "lp.forgot": "Forgot password",
          "lp.reset": "Reset password",
          "lp.back_register": "Create an account",
          "lp.forgot_link": "Forgot password?",
          "lp.username": "Username",
          "lp.email": "Email",
          "lp.password": "Password",
          "lp.confirm_password": "Confirm password",
          "lp.new_password": "New password",
          "lp.show": "Show",
          "lp.hide": "Hide",
          "lp.request_failed": "Request failed. Please try again later.",
          "lp.password_min": "Password must be at least {min} characters long.",
          "lp.password_mismatch": "Passwords do not match.",
          "lp.strength.weak": "Password strength: weak",
          "lp.strength.fair": "Password strength: fair",
          "lp.strength.good": "Password strength: good",
          "lp.strength.strong": "Password strength: strong"
        }
      };

      let lang = detectLanguage();

      function detectLanguage() {
        try {
          const stored = window.localStorage.getItem(STORAGE_KEY);
          if (stored && strings[stored]) return stored;
        } catch {
        }
        return String(navigator.language || "").toLowerCase().startsWith("zh") ? "zh-CN" : "en";
      }

      function extend(table) {
        for (const [code, entries] of Object.entries(table || {})) {
          strings[code] = { ...(strings[code] || {}), ...entries };
        }
      }

      function t(key, params) {
        let text = strings[lang]?.[key] ?? strings.en?.[key] ?? key;
        if (params) {
          for (const [name, value] of Object.entries(params)) text = text.split(`{${name}}`).join(String(value ?? ""));
        }
        return text;
      }

      function apply() {
        document.documentElement.lang = lang;
        for (const element of document.querySelectorAll("[data-i18n]")) element.textContent = t(element.dataset.i18n);
        for (const element of document.querySelectorAll("[data-i18n-placeholder]")) element.placeholder = t(element.dataset.i18nPlaceholder);
        for (const element of document.querySelectorAll("[data-lang]")) element.classList.toggle("active", element.dataset.lang === lang);
        const heading = document.querySelector("h1[data-i18n]");
        if (heading) document.title = `${t(heading.dataset.i18n)} - ${window.LP_SERVER_NAME || "March7thHoney"}`;
        document.dispatchEvent(new CustomEvent("lp:lang", { detail: lang }));
      }

      function setLanguage(next) {
        if (!strings[next]) return;
        lang = next;
        try { window.localStorage.setItem(STORAGE_KEY, next); } catch {
        }
        apply();
      }

      function setMessage(element, text, kind) {
        element.textContent = text;
        element.className = kind ? `message ${kind}` : "message";
      }

      function bindPasswordToggles() {
        for (const button of document.querySelectorAll("[data-toggle]")) {
          button.addEventListener("click", () => {
            const input = document.getElementById(button.dataset.toggle);
            if (!input) return;
            const reveal = input.type === "password";
            input.type = reveal ? "text" : "password";
            button.dataset.i18n = reveal ? "lp.hide" : "lp.show";
            button.textContent = t(button.dataset.i18n);
          });
        }
      }

      function scorePassword(value) {
        if (!value) return 0;
        let score = 0;
        if (value.length >= 8) score++;
        if (value.length >= 12) score++;
        if (/[a-z]/.test(value) && /[A-Z]/.test(value)) score++;
        if (/\d/.test(value) && /[^A-Za-z0-9]/.test(value)) score++;
        return Math.min(4, Math.max(1, score));
      }

      function bindStrength(inputId, meterId, labelId) {
        const input = document.getElementById(inputId);
        const meter = document.getElementById(meterId);
        const label = document.getElementById(labelId);
        if (!input || !meter) return;
        const update = () => {
          const score = scorePassword(input.value);
          meter.dataset.score = String(score);
          if (label) {
            const keys = ["", "lp.strength.weak", "lp.strength.fair", "lp.strength.good", "lp.strength.strong"];
            label.dataset.i18n = keys[score] || "";
            label.textContent = score ? t(keys[score]) : "";
          }
        };
        input.addEventListener("input", update);
        document.addEventListener("lp:lang", update);
      }

      async function post(path, payload, headers = { "Content-Type": "application/json" }) {
        const response = await fetch(path, {
          method: "POST",
          headers,
          body: JSON.stringify(payload)
        });
        const body = await response.json().catch(() => ({ retcode: -1, message: t("lp.request_failed") }));
        if (!response.ok || body.retcode !== 0) throw new Error(body.message || t("lp.request_failed"));
        return body;
      }

      function getDeviceFingerprint() {
        const timezone = Intl.DateTimeFormat().resolvedOptions().timeZone || "";
        const size = window.screen ? `${window.screen.width}x${window.screen.height}x${window.screen.colorDepth}` : "";
        return JSON.stringify({
          userAgent: navigator.userAgent || "",
          language: navigator.language || "",
          platform: navigator.platform || "",
          timezone,
          size,
          cores: navigator.hardwareConcurrency || 0,
          touch: navigator.maxTouchPoints || 0
        });
      }

      function init() {
        for (const button of document.querySelectorAll("[data-lang]")) {
          button.addEventListener("click", () => setLanguage(button.dataset.lang));
        }
        bindPasswordToggles();
        apply();
      }

      return { t, extend, apply, init, setMessage, bindStrength, post, getOrCreateDeviceId: playerBrowser.deviceId, getDeviceFingerprint, get lang() { return lang; } };
    })();
""";
    }
}
