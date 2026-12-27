using System.Net;
using System.Text.Json;
using March7thHoney.Database.Account;
using March7thHoney.Util;

namespace March7thHoney.WebServer.Pages;

/// <summary>
///     Renders /player with inline styles, translations and scripts for browsers and the embedded game webview,
///     without static files or external dependencies.
/// </summary>
public static class PlayerConsolePage
{
    public static string Render(string serverName, string configuredIcon, string serverLanguage)
    {
        var displayName = LoginPlatformPage.DisplayName(serverName);
        var encodedDisplayName = WebUtility.HtmlEncode(displayName);
        var encodedTitle = WebUtility.HtmlEncode($"Console · {displayName}");
        var bindingNotice = LegacyEmailBinding.Deadline is > 0 and var deadline &&
            Uri.TryCreate(ConfigManager.Config.ServerOption.Auth.LegacyEmailBindingUrl, UriKind.Absolute, out var link) &&
            link.Scheme == "https"
            ? $"<a href=\"{WebUtility.HtmlEncode(link.AbsoluteUri)}\">绑定已有账号 / Link UID · {DateTimeOffset.FromUnixTimeSeconds(deadline):yyyy-MM-dd HH:mm} UTC</a>" : "";
        var iconMarkup = LoginPlatformPage.RenderIconMarkup(configuredIcon, displayName);
        var faviconHref = WebUtility.HtmlEncode(BrandIcon.FaviconHref(configuredIcon, displayName));
        var serverNameJson = JsonSerializer.Serialize(displayName, WebJsonContext.Default.String);
        var languageJson = JsonSerializer.Serialize(serverLanguage, WebJsonContext.Default.String);
        var versionJson = JsonSerializer.Serialize(GameConstants.GAME_VERSION, WebJsonContext.Default.String);
        var loginLinks = ConfigManager.Config.ServerOption.LocalhostMode
            ? string.Empty
            : $$"""
      <div class="login-links">
        {{bindingNotice}}
        <a href="/login-platform/register.html" data-i18n="login.register">Create account</a>
        <a href="/login-platform/forgot-password.html" data-i18n="login.forgot">Forgot password</a>
      </div>
""";

        return $$"""
<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="robots" content="noindex, nofollow">
  <meta name="color-scheme" content="light dark">
  <script>try{const s=localStorage.getItem("m7-color-scheme");if(s==="light"||s==="dark")document.querySelector('meta[name="color-scheme"]').content=s;}catch{}</script>
  <link rel="icon" href="{{faviconHref}}">
  <title>{{encodedTitle}}</title>
  <style>
{{PlayerConsoleStyles.Render()}}
  </style>
</head>
<body>
  <section id="login-view" class="login-view">
    <div class="login-card">
      <div class="brand">
        <span class="brand-mark" aria-hidden="true">{{iconMarkup}}</span>
        <div>
          <p class="eyebrow" data-i18n="login.eyebrow">Player Console</p>
          <h1>{{encodedDisplayName}}</h1>
        </div>
      </div>
      <p class="muted small" data-i18n="login.intro"></p>
      <form id="login-form" class="stack" autocomplete="on">
        <label class="field">
          <span data-i18n="login.identifier_label">Username, email or UID</span>
          <input id="login-identifier" name="identifier" type="text" maxlength="254" autocomplete="username" autocapitalize="none" spellcheck="false" required>
        </label>
        <label class="field">
          <span data-i18n="login.password_label">Password</span>
          <div class="input-row">
            <input id="login-password" name="password" type="password" autocomplete="current-password">
            <button id="login-toggle" class="btn ghost small" type="button">Show</button>
          </div>
        </label>
        <label class="remember">
          <input id="login-remember" type="checkbox" checked>
          <span data-i18n="login.remember">Stay signed in on this device</span>
        </label>
        <button class="btn primary block" type="submit" data-i18n="login.submit">Sign in</button>
        <p id="login-message" class="message" role="status" aria-live="polite"></p>
      </form>
{{loginLinks}}
      <div class="login-foot">
        <div class="lang-switch" role="group" aria-label="Language">
          <button type="button" data-lang="zh-CN">中文</button>
          <button type="button" data-lang="en">EN</button>
        </div>
        <button class="icon-btn" type="button" data-theme-toggle data-i18n-title="shell.theme" aria-label="Switch color theme">
          <svg class="icon-sun" viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="10" cy="10" r="3.6"/><path d="M10 2.5v2M10 15.5v2M2.5 10h2M15.5 10h2M4.7 4.7l1.4 1.4M13.9 13.9l1.4 1.4M15.3 4.7l-1.4 1.4M6.1 13.9l-1.4 1.4"/></svg>
          <svg class="icon-moon" viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.6"><path d="M15.5 12.8A6.5 6.5 0 0 1 7.2 4.5a6.5 6.5 0 1 0 8.3 8.3z"/></svg>
        </button>
      </div>
    </div>
  </section>

  <div id="app" class="app hidden">
    <header class="topbar">
      <div class="brand">
        <span class="brand-mark" aria-hidden="true">{{iconMarkup}}</span>
        <div>
          <strong>{{encodedDisplayName}}</strong>
          <span><span data-i18n="app.title">Console</span> · v{{GameConstants.GAME_VERSION}}</span>
        </div>
      </div>
      <div class="topbar-actions">
        <span id="player-chip" class="chip subtle mono"></span>
        <span id="status-chip" class="chip"></span>
        <button class="icon-btn" type="button" data-theme-toggle data-i18n-title="shell.theme" aria-label="Switch color theme">
          <svg class="icon-sun" viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="10" cy="10" r="3.6"/><path d="M10 2.5v2M10 15.5v2M2.5 10h2M15.5 10h2M4.7 4.7l1.4 1.4M13.9 13.9l1.4 1.4M15.3 4.7l-1.4 1.4M6.1 13.9l-1.4 1.4"/></svg>
          <svg class="icon-moon" viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.6"><path d="M15.5 12.8A6.5 6.5 0 0 1 7.2 4.5a6.5 6.5 0 1 0 8.3 8.3z"/></svg>
        </button>
        <div class="lang-switch" role="group" aria-label="Language">
          <button type="button" data-lang="zh-CN">中文</button>
          <button type="button" data-lang="en">EN</button>
        </div>
        <button id="refresh-btn" class="btn ghost small" type="button" data-i18n="shell.refresh">Refresh</button>
        <button id="logout-btn" class="btn ghost small" type="button" data-i18n="shell.logout">Sign out</button>
      </div>
    </header>

    <nav id="tabs" class="tabs" aria-label="Console sections"></nav>

    <main class="content">
      <div id="view-root" class="view-root"></div>
    </main>
  </div>

  <div id="toast-host" class="toast-host" aria-live="polite"></div>
  <dialog id="modal-dialog" class="modal" aria-labelledby="modal-title" closedby="any"></dialog>

  <script>
{{PlayerConsoleI18n.Render()}}
    window.M7_CONSOLE_CONFIG = {
      serverName: {{serverNameJson}},
      language: {{languageJson}},
      version: {{versionJson}}
    };
  </script>
  <script>
{{PlayerBrowserScript.Helpers}}
{{PlayerConsoleScripts.Render()}}
  </script>
</body>
</html>
""";
    }
}
