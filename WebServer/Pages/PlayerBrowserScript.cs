namespace March7thHoney.WebServer.Pages;

internal static class PlayerBrowserScript
{
    public const string Helpers = """
    const playerBrowser = (() => {
      function deviceId() {
        const key = "march7thhoney.registration.device_id";
        try {
          const existing = localStorage.getItem(key);
          if (existing && /^[a-zA-Z0-9-]{1,128}$/.test(existing)) return existing;
          const id = window.crypto?.randomUUID?.() || `${Date.now().toString(36)}-${Math.random().toString(36).slice(2)}`;
          localStorage.setItem(key, id);
          return id;
        } catch { return ""; }
      }
      function headers() {
        const id = deviceId();
        return { "Content-Type": "application/json", "X-M7-Console": "browser", ...(id ? { "x-rpc-device_id": id } : {}) };
      }
      return { deviceId, headers };
    })();
""";
}
