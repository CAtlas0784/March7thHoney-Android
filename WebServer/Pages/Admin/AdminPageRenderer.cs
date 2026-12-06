using System.Net;
using System.Text.Json;
using March7thHoney.Command;
using March7thHoney.Util;

namespace March7thHoney.WebServer.Pages;

/// <summary>
///     Renders the single-page admin console. Everything (styles, translations, scripts) is inlined so the page
///     works with no static file directory and no external dependencies.
/// </summary>
public static class AdminPageRenderer
{
    public static string Render(string serverName)
    {
        var displayName = string.IsNullOrWhiteSpace(serverName) ? "March7thHoney" : serverName.Trim();
        var encodedDisplayName = WebUtility.HtmlEncode(displayName);
        var encodedTitle = WebUtility.HtmlEncode($"Admin · {displayName}");
        var configuredIcon = ConfigManager.Config.ServerOption.Auth.RegistrationPageIcon;
        var iconMarkup = BrandIcon.RenderMarkup(configuredIcon, displayName);
        var faviconHref = WebUtility.HtmlEncode(BrandIcon.FaviconHref(configuredIcon, displayName));
        var serverNameJson = JsonSerializer.Serialize(displayName, WebJsonContext.Default.String);
        var languageJson = JsonSerializer.Serialize(ConfigManager.Config.ServerOption.Language ?? "EN",
            WebJsonContext.Default.String);
        var versionJson = JsonSerializer.Serialize(GameConstants.GAME_VERSION, WebJsonContext.Default.String);
        var knownPermissionsJson =
            JsonSerializer.Serialize(CommandPermissions.KnownPermissions().ToArray(), WebJsonContext.Default.StringArray);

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
{{AdminPageStyles.Render()}}
  </style>
</head>
<body>
  <section id="login-view" class="login-view">
    <div class="login-card">
      <div class="login-brand">
        <span class="brand-mark" aria-hidden="true">{{iconMarkup}}</span>
        <div>
          <p class="eyebrow" data-i18n="login.eyebrow">Server Admin</p>
          <h1>{{encodedDisplayName}}</h1>
        </div>
      </div>
      <form id="login-form" class="stack" autocomplete="on">
        <label class="field">
          <span data-i18n="login.key_label">Admin key</span>
          <div class="input-row">
            <input id="login-key" name="admin_key" type="password" autocomplete="current-password" required>
            <button id="login-toggle-key" class="btn ghost small" type="button">Show</button>
          </div>
        </label>
        <button class="btn primary block" type="submit" data-i18n="login.submit">Sign in</button>
        <p id="login-message" class="message" role="status" aria-live="polite"></p>
        <p class="muted small" data-i18n="login.hint"></p>
      </form>
      <div class="login-foot">
        <div class="lang-switch" role="group" aria-label="Language">
          <button type="button" data-lang="zh-CN">中文</button>
          <button type="button" data-lang="en">EN</button>
        </div>
        <button class="icon-btn small" type="button" data-theme-toggle data-i18n-title="shell.theme" aria-label="Switch color theme">
          <svg class="icon-sun" viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.6"><circle cx="10" cy="10" r="3.6"/><path d="M10 2.5v2M10 15.5v2M2.5 10h2M15.5 10h2M4.7 4.7l1.4 1.4M13.9 13.9l1.4 1.4M15.3 4.7l-1.4 1.4M6.1 13.9l-1.4 1.4"/></svg>
          <svg class="icon-moon" viewBox="0 0 20 20" width="16" height="16" fill="none" stroke="currentColor" stroke-width="1.6"><path d="M15.5 12.8A6.5 6.5 0 0 1 7.2 4.5a6.5 6.5 0 1 0 8.3 8.3z"/></svg>
        </button>
      </div>
    </div>
  </section>

  <div id="app" class="app hidden">
    <header class="topbar">
      <button id="nav-toggle" class="icon-btn mobile-only" type="button" data-i18n-title="shell.menu" aria-label="Menu">
        <svg viewBox="0 0 20 20" width="18" height="18" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round"><path d="M3 5h14M3 10h14M3 15h14"/></svg>
      </button>
      <div class="brand">
        <span class="brand-mark" aria-hidden="true">{{iconMarkup}}</span>
        <div>
          <strong>{{encodedDisplayName}}</strong>
          <span><span data-i18n="app.title">Admin</span> · v{{GameConstants.GAME_VERSION}}</span>
        </div>
      </div>
      <div class="topbar-actions">
        <span id="clock" class="chip subtle mono"></span>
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

    <div class="layout">
      <aside id="sidebar" class="sidebar">
        <nav id="nav" aria-label="Admin modules"></nav>
        <div id="session-info" class="sidebar-foot"></div>
      </aside>
      <main class="content">
        <div class="module-head">
          <div>
            <p id="module-kicker" class="eyebrow"></p>
            <h2 id="module-title"></h2>
          </div>
          <div id="module-actions" class="module-actions"></div>
        </div>
        <div id="module-root" class="module-root"></div>
      </main>
    </div>
  </div>

  <div id="toast-host" class="toast-host" aria-live="polite"></div>
  <dialog id="modal-dialog" class="modal" aria-labelledby="modal-title" closedby="any"></dialog>

  <script>
{{AdminPageI18n.Render()}}
    window.M7_ADMIN_CONFIG = {
      serverName: {{serverNameJson}},
      language: {{languageJson}},
      version: {{versionJson}},
      knownPermissions: {{knownPermissionsJson}}
    };
  </script>
  <script>
{{AdminPageScripts.Render()}}
  </script>
</body>
</html>
""";
    }
}
