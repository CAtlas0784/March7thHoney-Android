namespace March7thHoney.WebServer.Pages;

/// <summary>
///     Shared console helpers; tab partials are concatenated into the same closure.
///     Runtime configuration comes from <c>window.M7_CONSOLE_CONFIG</c>, not render-time templating.
/// </summary>
public static partial class PlayerConsoleScripts
{
    public static string Render()
    {
        return string.Concat(
            Core(),
            OverviewView(),
            QuickView(),
            GridFightView(),
            RescueView(),
            ConsoleView(),
            ReferenceView(),
            HandbookView(),
            EmailView(),
            Boot());
    }

    private static string Boot()
    {
        return """

      init();
    })();
""";
    }

    private static string Core()
    {
        return """
    (() => {
      "use strict";

      const config = window.M7_CONSOLE_CONFIG || {};
      const I18N = window.M7_CONSOLE_I18N || {};
      const STORAGE = { lang: "m7-console-lang", tab: "m7-console-tab", history: "m7-console-history", theme: "m7-color-scheme" };

      const state = {
        lang: resolveLanguage(),
        player: null,
        profile: null,
        gameData: null,
        catalog: [],
        activeTab: null,
        pending: null
      };

      const views = [];

      function registerView(view) {
        views.push(view);
      }

      function findView(id) {
        if (id === "email") id = "account";
        if (id === "quick") id = "workshop";
        return views.find(view => view.id === id) || null;
      }

      // ------------------------------------------------------------ storage
      function readStorage(key) {
        try { return window.localStorage.getItem(key); } catch { return null; }
      }

      function writeStorage(key, value) {
        try {
          if (value === null || value === undefined) window.localStorage.removeItem(key);
          else window.localStorage.setItem(key, value);
        } catch {
        }
      }

      // --------------------------------------------------------------- i18n
      function resolveLanguage() {
        const stored = readStorage(STORAGE.lang);
        if (stored && I18N[stored]) return stored;
        const server = String(config.language || "").toUpperCase();
        if (server === "CHS" || server === "CHT") return "zh-CN";
        return String(navigator.language || "").toLowerCase().startsWith("zh") ? "zh-CN" : "en";
      }

      function t(key, params) {
        const table = I18N[state.lang] || {};
        const fallback = I18N.en || {};
        let text = table[key] ?? fallback[key] ?? key;
        if (params) {
          for (const [name, value] of Object.entries(params)) text = text.split(`{${name}}`).join(String(value ?? ""));
        }
        return text;
      }

      function hasTranslation(key) {
        return (I18N[state.lang] && key in I18N[state.lang]) || (I18N.en && key in I18N.en);
      }

      function propLabel(prop) {
        const key = `prop.${prop}`;
        return hasTranslation(key) ? t(key) : prop;
      }

      function setLanguage(lang) {
        if (!I18N[lang]) return;
        state.lang = lang;
        writeStorage(STORAGE.lang, lang);
        document.documentElement.lang = lang;
        renderStaticText();
        if (state.player) {
          renderShell();
          activateTab(state.activeTab);
        }
      }

      function toggleColorScheme() {
        const meta = $('meta[name="color-scheme"]');
        if (!meta) return;
        const stored = readStorage(STORAGE.theme);
        const systemDark = window.matchMedia("(prefers-color-scheme: dark)").matches;
        const currentDark = stored ? stored === "dark" : systemDark;
        const target = currentDark ? "light" : "dark";
        const systemScheme = systemDark ? "dark" : "light";
        if (target === systemScheme) {
          writeStorage(STORAGE.theme, null);
          meta.content = "light dark";
        } else {
          writeStorage(STORAGE.theme, target);
          meta.content = target;
        }
      }

      // ------------------------------------------------------------ helpers
      class Raw {
        constructor(value) { this.value = value; }
        toString() { return this.value; }
      }

      function raw(value) { return new Raw(String(value ?? "")); }

      function renderValue(value) {
        if (value === null || value === undefined || value === false) return "";
        if (value instanceof Raw) return value.value;
        if (Array.isArray(value)) return value.map(renderValue).join("");
        return escapeHtml(String(value));
      }

      function html(strings, ...values) {
        let out = "";
        for (let i = 0; i < strings.length; i++) {
          out += strings[i];
          if (i < values.length) out += renderValue(values[i]);
        }
        return new Raw(out);
      }

      function escapeHtml(value) {
        return String(value ?? "")
          .replaceAll("&", "&amp;")
          .replaceAll("<", "&lt;")
          .replaceAll(">", "&gt;")
          .replaceAll('"', "&quot;")
          .replaceAll("'", "&#039;");
      }

      function $(selector, root) { return (root || document).querySelector(selector); }
      function $$(selector, root) { return Array.from((root || document).querySelectorAll(selector)); }

      function on(root, selector, event, handler) {
        for (const element of $$(selector, root)) element.addEventListener(event, handler);
      }

      function debounce(fn, delay) {
        let timer = null;
        return (...args) => {
          clearTimeout(timer);
          timer = setTimeout(() => fn(...args), delay);
        };
      }

      function clamp(value, min, max) { return Math.min(max, Math.max(min, value)); }

      function fmtNum(val) {
        return new Intl.NumberFormat(state.lang).format(Number(val) || 0);
      }

      function fmtTime(unix) {
        const ts = Number(unix) || 0;
        if (ts <= 0) return t("common.none");
        return new Date(ts * 1000).toLocaleString(state.lang);
      }

      function option(value, label, selected) {
        return html`<option value="${value}" ${String(value) === String(selected) ? "selected" : ""}>${label}</option>`;
      }

      function chip(label, kind) {
        return html`<span class="chip ${kind || ""}">${label}</span>`;
      }

      function metric(label, value, hint) {
        return html`
          <article class="metric">
            <span class="metric-label">${label}</span>
            <strong class="metric-value">${value}</strong>
            ${hint ? html`<span class="metric-hint">${hint}</span>` : ""}
          </article>`;
      }

      function kv(label, value) {
        return html`<div class="kv"><span>${label}</span><div class="mono">${value}</div></div>`;
      }

      function emptyState(text) { return html`<div class="empty">${text}</div>`; }
      function loadingState(text) { return html`<div class="empty">${text || t("common.loading")}</div>`; }

      function errorMessage(error) {
        return (error && error.message) || String(error || "");
      }

      // ---------------------------------------------------------------- api
      async function api(path, body) {
        const response = await fetch(path, { method: "POST", headers: playerBrowser.headers(),
          credentials: "same-origin", body: JSON.stringify(body || {}) });
        let payload = null;
        try { payload = await response.json(); } catch { /* non-JSON error page */ }

        if (response.status === 401 && state.player) {
          clearSession(true);
          throw new Error((payload && payload.message) || t("login.session_expired"));
        }
        if (!payload) throw new Error(`HTTP ${response.status}`);
        if (payload.retcode !== 0) throw new Error(payload.message || `HTTP ${response.status}`);
        return payload;
      }

      async function run(button, action, successMessage) {
        if (button) button.disabled = true;
        try {
          const result = await action();
          const message = typeof successMessage === "function" ? successMessage(result) : successMessage;
          if (message) toast(message, "good");
          return result;
        } catch (error) {
          toast(errorMessage(error), "bad");
          return null;
        } finally {
          if (button) button.disabled = false;
        }
      }

      function toast(message, kind) {
        const host = $("#toast-host");
        if (!host || !message) return;
        const node = document.createElement("div");
        node.className = `toast ${kind || ""}`;
        node.textContent = message;
        node.addEventListener("click", () => node.remove());
        host.appendChild(node);
        requestAnimationFrame(() => node.classList.add("show"));
        setTimeout(() => {
          node.classList.remove("show");
          setTimeout(() => node.remove(), 220);
        }, kind === "bad" ? 6500 : 3800);
      }

      function confirmDialog({ title, message, confirmLabel, danger }) {
        return new Promise(resolve => {
          const dialog = $("#modal-dialog");
          if (!dialog) { resolve(false); return; }
          dialog.returnValue = "";
          dialog.innerHTML = String(html`
            <h1 id="modal-title">${title || t("common.confirm")}</h1>
            ${message ? html`<div class="modal-message">${message}</div>` : ""}
            <form method="dialog" class="modal-actions">
              <button class="btn ghost" value="cancel" ${danger ? "autofocus" : ""}>${t("common.cancel")}</button>
              <button class="btn ${danger ? "danger" : "primary"}" value="ok" ${danger ? "" : "autofocus"}>${confirmLabel || t("common.confirm")}</button>
            </form>`);

          let settled = false;
          const onClose = () => {
            if (settled) return;
            settled = true;
            const ok = dialog.returnValue === "ok";
            dialog.removeEventListener("close", onClose);
            dialog.returnValue = "";
            dialog.innerHTML = "";
            resolve(ok);
          };
          dialog.addEventListener("close", onClose);

          if (!("closedBy" in HTMLDialogElement.prototype)) {
            let pressedOutside = false;
            const outside = e => {
              const r = dialog.getBoundingClientRect();
              return e.clientX < r.left || e.clientX > r.right || e.clientY < r.top || e.clientY > r.bottom;
            };
            dialog.addEventListener("pointerdown", e => { pressedOutside = outside(e); });
            dialog.addEventListener("pointerup", e => { if (pressedOutside && outside(e)) dialog.close("cancel"); });
          }

          dialog.showModal();
        });
      }

      async function copyText(value) {
        try {
          await navigator.clipboard.writeText(String(value));
          toast(t("common.copied"), "good");
        } catch {
          toast(t("common.copy_failed"), "bad");
        }
      }

      // ------------------------------------------------------- command model
      const commandModel = {
        byName: new Map(),
        aliases: new Map(),

        rebuild(catalog) {
          this.byName = new Map();
          this.aliases = new Map();
          for (const command of catalog || []) {
            const entry = {
              ...command,
              signatures: parseUsage(command.usage, command.name)
            };
            this.byName.set(command.name.toLowerCase(), entry);
            for (const alias of command.aliases || []) this.aliases.set(String(alias).toLowerCase(), command.name.toLowerCase());
          }
        },

        resolve(name) {
          if (!name) return null;
          const key = String(name).replace(/^\//, "").toLowerCase();
          return this.byName.get(key) || this.byName.get(this.aliases.get(key)) || null;
        },

        allowed(name) {
          const command = this.resolve(name);
          return Boolean(command && command.allowed);
        }
      };

      function parseUsage(usage, name) {
        const signatures = [];
        for (const line of String(usage || "").split(/\r?\n/)) {
          const trimmed = line.trim();
          if (!trimmed) continue;
          const slash = trimmed.indexOf("/");
          if (slash < 0) continue;
          const body = trimmed.slice(slash);
          if (!body.toLowerCase().startsWith(`/${String(name).toLowerCase()}`)) continue;
          const tokens = splitArgs(body);
          if (tokens.length) signatures.push({ text: body, tokens });
        }
        return signatures;
      }

      function splitArgs(text) {
        const tokens = [];
        let current = "";
        let quote = "";
        let depth = 0;
        for (const char of String(text || "")) {
          if (quote) {
            current += char;
            if (char === quote) quote = "";
            continue;
          }
          if (char === '"' || char === "'") { quote = char; current += char; continue; }
          if (char === "<" || char === "[") depth++;
          if (char === ">" || char === "]") depth = Math.max(0, depth - 1);
          if (/\s/.test(char) && depth === 0) {
            if (current) { tokens.push(current); current = ""; }
            continue;
          }
          current += char;
        }
        if (current) tokens.push(current);
        return tokens;
      }

      function describeInput(text, caret) {
        const upToCaret = String(text || "").slice(0, caret === undefined ? (text || "").length : caret);
        const tokens = splitArgs(upToCaret);
        const trailingSpace = /\s$/.test(upToCaret);
        const index = trailingSpace ? tokens.length : Math.max(0, tokens.length - 1);
        const command = commandModel.resolve(tokens[0] || "");
        if (!command) return { tokens, index, command: null, signature: null, argIndex: index };

        let best = null;
        let bestScore = -1;
        for (const signature of command.signatures) {
          let score = 0;
          for (let i = 1; i < signature.tokens.length && i < tokens.length; i++) {
            const expected = signature.tokens[i];
            if (expected.startsWith("<") || expected.startsWith("[")) break;
            if (expected.toLowerCase() === String(tokens[i]).toLowerCase()) score += 2;
            else if (!trailingSpace && i === tokens.length - 1 && expected.toLowerCase().startsWith(String(tokens[i]).toLowerCase())) score += 1;
            else { score = -1; break; }
          }
          if (score > bestScore) { bestScore = score; best = signature; }
        }
        if (!best) best = command.signatures[0] || null;
        return { tokens, index, command, signature: best, argIndex: index };
      }

      const SECTION_HINTS = [
        { section: "Avatar", patterns: [/avatar/i, /character/i, /角色/, /角色ID/] },
        { section: "Item", patterns: [/item/i, /物品/, /道具/] },
        { section: "StageId", patterns: [/stage/i, /关卡/, /战斗/] },
        { section: "MainMission", patterns: [/mission/i, /quest/i, /任务/] },
        { section: "RogueBuff", patterns: [/buff/i, /祝福/] },
        { section: "RogueMiracle", patterns: [/miracle/i, /curio/i, /奇物/] }
      ];

      function sectionForArgument(commandName, placeholder) {
        const text = String(placeholder || "");
        for (const hint of SECTION_HINTS) {
          if (hint.patterns.some(pattern => pattern.test(text))) return hint.section;
        }
        const name = String(commandName || "").toLowerCase();
        if (/^id\b|ID/.test(text.replace(/[<>\[\]]/g, ""))) {
          if (name === "give" || name === "remove") return "Item";
          if (name === "avatar" || name === "lineup" || name === "hero") return "Avatar";
        }
        return null;
      }

      // ------------------------------------------------------------- handbook
      const handbook = {
        cache: {},
        languages: null,
        pending: {},
        defaultLang() {
          const langs = this.languages || [];
          const preferred = state.lang === "zh-CN" ? ["CHS", "CHT", "EN"] : ["EN", "CHS", "CHT"];
          for (const candidate of preferred) {
            const match = langs.find(lang => lang.toUpperCase() === candidate);
            if (match) return match;
          }
          return langs[0] || null;
        },
        async loadLanguages() {
          if (this.languages) return this.languages;
          try {
            const response = await fetch("/handbook/languages");
            const payload = await response.json();
            this.languages = payload.languages || [];
          } catch {
            this.languages = [];
          }
          return this.languages;
        },
        async load(lang) {
          if (this.cache[lang]) return this.cache[lang];
          if (this.pending[lang]) return this.pending[lang];
          this.pending[lang] = (async () => {
            const response = await fetch(`/handbook/content?lang=${encodeURIComponent(lang)}`);
            if (!response.ok) throw new Error(t("handbook.load_failed"));
            const parsed = this.parse(await response.text());
            this.cache[lang] = parsed;
            delete this.pending[lang];
            return parsed;
          })();
          return this.pending[lang];
        },
        canonicalSections: ["Command", "Avatar", "Item", "StageId", "MainMission", "SubMission", "RogueBuff",
          "RogueMiracle", "CurrencyWarRole", "CurrencyWarTrait", "CurrencyWarEquipment", "CurrencyWarConsumable",
          "CurrencyWarOrb", "CurrencyWarPortal", "CurrencyWarAugment", "CurrencyWarPetPal", "CurrencyWarDivision",
          "CurrencyWarRoute", "RogueDiceSurface", "RogueDialogue"],
        parse(text) {
          const sections = {};
          const order = [];
          let current = null;
          let headingIndex = -1;
          for (const line of text.split(/\r?\n/)) {
            if (line.startsWith("#")) {
              const name = line.slice(1).trim();
              if (!name) continue;
              headingIndex++;
              if (headingIndex === 0 && /\d{4}/.test(name)) {
                headingIndex--;
                continue;
              }
              current = this.canonicalSections[headingIndex] || name;
              if (!sections[current]) {
                sections[current] = { title: name, entries: [], index: new Map(), lines: [] };
                order.push(current);
              }
              continue;
            }
            if (!current) continue;
            const section = sections[current];
            const match = /^\s*(\d+)\s*:\s*(.*)$/.exec(line);
            if (match) {
              const entry = { id: Number(match[1]), text: match[2].trim() };
              section.entries.push(entry);
              if (!section.index.has(entry.id)) section.index.set(entry.id, entry.text);
            } else if (line.trim()) {
              section.lines.push(line);
            }
          }
          return { sections, order };
        },
        book() {
          const lang = this.defaultLang();
          return lang ? this.cache[lang] : null;
        },
        async ensureDefault() {
          await this.loadLanguages();
          const lang = this.defaultLang();
          if (!lang) return null;
          try { return await this.load(lang); } catch { return null; }
        },
        entries(section) {
          return this.book()?.sections[section]?.entries || [];
        },
        name(section, id) {
          return this.book()?.sections[section]?.index.get(Number(id)) || "";
        },
        search(section, query, limit, predicate) {
          let entries = this.entries(section);
          if (predicate) entries = entries.filter(predicate);
          if (!entries.length) return [];
          const text = String(query || "").trim().toLowerCase();
          if (!text) return entries.slice(0, limit || 24);
          return entries
            .filter(entry => String(entry.id).startsWith(text) || entry.text.toLowerCase().includes(text))
            .slice(0, limit || 24);
        },
        resolveId(section, value) {
          const text = String(value || "").trim();
          if (!text) return "";
          if (/^-?\d+$/.test(text)) return text;
          const match = this.search(section, text, 1)[0];
          return match ? String(match.id) : text;
        }
      };

      // -------------------------------------------------------------- shell
      const els = {};

      function cacheElements() {
        els.loginView = $("#login-view");
        els.loginForm = $("#login-form");
        els.loginIdentifier = $("#login-identifier");
        els.loginPassword = $("#login-password");
        els.loginToggle = $("#login-toggle");
        els.loginRemember = $("#login-remember");
        els.loginMessage = $("#login-message");
        els.app = $("#app");
        els.tabs = $("#tabs");
        els.viewRoot = $("#view-root");
        els.playerChip = $("#player-chip");
        els.statusChip = $("#status-chip");
        els.refreshButton = $("#refresh-btn");
        els.logoutButton = $("#logout-btn");
      }

      const ICONS = {
        overview: '<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><circle cx="10" cy="6.8" r="3"/><path d="M4 16.5c0-2.8 2.7-4.5 6-4.5s6 1.7 6 4.5"/></svg>',
        gridfight: '<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.6"><path d="m10 2 7 7-7 9-7-9zM3 9h14M7 9l3 9 3-9M7 9l3-7 3 7"/></svg>',
        workshop: '<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><path d="m10 2.8 6 3.7v7l-6 3.7-6-3.7v-7z"/><path d="M10 10v7.2M4 6.5l6 3.5 6-3.5"/></svg>',
        rescue: '<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><circle cx="10" cy="10" r="7"/><path d="m7.3 7.3 2.2 2.2m1 1 2.2 2.2m0-5.4-2.2 2.2m-1 1-2.2 2.2"/></svg>',
        console: '<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><rect x="2.5" y="3.5" width="15" height="13" rx="1.8"/><path d="m6 8 2.5 2L6 12M11 12.5h3"/></svg>',
        account: '<svg viewBox="0 0 20 20" width="15" height="15" fill="none" stroke="currentColor" stroke-width="1.65" stroke-linecap="round" stroke-linejoin="round"><rect x="4" y="8.8" width="12" height="8" rx="1.6"/><path d="M7 8.8V6.3a3 3 0 0 1 6 0v2.5"/></svg>'
      };

      function renderStaticText() {
        for (const element of $$("[data-i18n]")) element.textContent = t(element.dataset.i18n);
        for (const element of $$("[data-i18n-title]")) element.title = t(element.dataset.i18nTitle);
        for (const element of $$("[data-lang]")) element.classList.toggle("active", element.dataset.lang === state.lang);
        els.loginToggle.textContent = els.loginPassword.type === "password" ? t("login.show") : t("login.hide");
        document.title = `${t("app.title")} · ${config.serverName || "March7thHoney"}`;
      }

      function renderShell() {
        const player = state.player;
        if (!player) return;
        els.playerChip.textContent = t("shell.player_chip", { uid: player.uid, role: player.role });
        els.statusChip.textContent = player.online ? t("shell.online") : t("shell.offline");
        els.statusChip.className = `chip ${player.online ? "good" : "subtle"}`;

        const visibleViews = views.filter(v => !v.hidden);
        els.tabs.innerHTML = String(html`${visibleViews.map(view => html`
          <button type="button" class="tab ${view.id === state.activeTab ? "active" : ""}" role="tab"
                  aria-selected="${view.id === state.activeTab ? "true" : "false"}" data-tab="${view.id}">
            ${raw(ICONS[view.id] || "")}<span>${t(`tab.${view.id}`)}</span>
          </button>`)}`);
        on(els.tabs, "[data-tab]", "click", event => activateTab(event.currentTarget.dataset.tab));
      }

      function activateTab(id) {
        const view = findView(id) || views[0];
        if (!view) return;
        findView(state.activeTab)?.unload?.();
        state.activeTab = view.id;
        writeStorage(STORAGE.tab, view.id);
        for (const button of $$("[data-tab]", els.tabs)) {
          const active = button.dataset.tab === view.id;
          button.classList.toggle("active", active);
          button.setAttribute("aria-selected", active ? "true" : "false");
        }
        els.viewRoot.innerHTML = String(loadingState());

        const token = Symbol("render");
        state.pending = token;
        Promise.resolve(view.load ? view.load() : null)
          .then(() => {
            if (state.pending !== token) return;
            view.render(els.viewRoot);
          })
          .catch(error => {
            if (state.pending !== token) return;
            els.viewRoot.innerHTML = String(html`<section class="panel"><div class="empty bad">${errorMessage(error)}</div></section>`);
          });
      }

      async function execute(command, button) {
        const text = String(command || "").trim();
        if (!text) {
          toast(t("console.empty"), "bad");
          return null;
        }
        if (!state.player?.online) {
          toast(t("console.offline"), "bad");
          pushConsoleEntry(text, t("console.offline"), false);
          return null;
        }
        if (button) button.disabled = true;
        try {
          const payload = await api("/player/exec", { command: text });
          pushConsoleEntry(text, payload.output || t("console.no_result"), true);
          state.profile = null;
          return payload;
        } catch (error) {
          pushConsoleEntry(text, errorMessage(error), false);
          toast(errorMessage(error), "bad");
          return null;
        } finally {
          if (button) button.disabled = false;
        }
      }

      // ------------------------------------------------------------- session
      async function refreshPlayer() {
        const payload = await api("/player/session", {});
        state.player = payload.data;
        renderShell();
        return state.player;
      }

      async function loadProfile(force = false) {
        if (state.profile && !force) return state.profile;
        const payload = await api("/player/profile", {});
        state.profile = payload.data;
        if (state.player) {
          state.player.online = state.profile.online;
          state.player.level = state.profile.level;
          state.player.nickname = state.profile.nickname;
          renderShell();
        }
        return state.profile;
      }

      async function ensureGameData() {
        if (state.gameData) return state.gameData;
        const payload = await api("/player/gamedata", {});
        state.gameData = payload.data;
        return state.gameData;
      }

      async function loadCatalog() {
        const payload = await api("/player/catalog", {});
        state.catalog = payload.data.commands || [];
        commandModel.rebuild(state.catalog);
        state.catalogMeta = { role: payload.data.role, allowed: payload.data.allowed_count, count: payload.data.count };
        return state.catalog;
      }

      async function handleLogin(event) {
        event.preventDefault();
        const identifier = els.loginIdentifier.value.trim();
        if (!identifier) {
          setLoginMessage(t("login.identifier_required"), "bad");
          return;
        }
        setLoginMessage(t("login.signing_in"), "");
        const button = $("button[type=submit]", els.loginForm);
        button.disabled = true;
        try {
          await api("/player/login", { identifier, password: els.loginPassword.value, remember: els.loginRemember.checked });
          els.loginPassword.value = "";
          state.profile = null;
          await refreshPlayer();
          setLoginMessage("", "");
          await enterWorkspace();
        } catch (error) {
          setLoginMessage(errorMessage(error), "bad");
        } finally {
          button.disabled = false;
        }
      }

      async function enterWorkspace() {
        els.loginView.classList.add("hidden");
        els.app.classList.remove("hidden");
        try {
          await loadCatalog();
        } catch (error) {
          toast(errorMessage(error), "bad");
        }
        handbook.ensureDefault();
        renderShell();
        const stored = readStorage(STORAGE.tab);
        activateTab(location.hash === "#email" ? "account" : (findView(stored)?.id || views[0]?.id));
      }

      async function restoreSession() {
        try {
          await refreshPlayer();
          await enterWorkspace();
        } catch {
          clearSession(false);
        }
      }

      async function handleLogout() {
        try { await api("/player/logout", {}); }
        catch (error) { toast(errorMessage(error), "bad"); return; }
        clearSession(false);
        toast(t("login.signed_out"), "");
      }

      function clearSession(expired) {
        findView(state.activeTab)?.unload?.();
        state.pending = null;
        gridFight.status = null;
        gridFight.log = [];
        state.player = null;
        state.profile = null;
        state.catalog = [];
        els.app.classList.add("hidden");
        els.loginView.classList.remove("hidden");
        setLoginMessage(expired ? t("login.session_expired") : "", expired ? "bad" : "");
        setTimeout(() => els.loginIdentifier.focus(), 50);
      }

      function setLoginMessage(text, kind) {
        els.loginMessage.textContent = text;
        els.loginMessage.className = `message ${kind || ""}`;
      }

      function bindInputPicker(root, inputSelector, listSelector, section, predicate, onPicked) {
        const input = $(inputSelector, root);
        const list = $(listSelector, root);
        if (!input || !list) return;

        const paint = () => {
          const matches = handbook.search(section, input.value, 30, predicate);
          if (!matches.length) {
            list.classList.add("hidden");
            list.innerHTML = "";
            return;
          }
          list.classList.remove("hidden");
          list.innerHTML = String(html`${matches.map(entry => html`
            <button type="button" class="picker-item" data-pick="${entry.id}" data-pick-name="${entry.text}">
              <span class="id">${entry.id}</span><span class="name">${entry.text}</span>
            </button>`)}`);
          on(list, "[data-pick]", "mousedown", event => {
            event.preventDefault();
            const pickedId = event.currentTarget.dataset.pick;
            input.value = pickedId;
            list.classList.add("hidden");
            if (onPicked) onPicked(pickedId, event.currentTarget.dataset.pickName || "");
          });
        };

        input.addEventListener("input", paint);
        input.addEventListener("focus", paint);
        input.addEventListener("blur", () => setTimeout(() => list.classList.add("hidden"), 140));
      }

      // ---------------------------------------------------------------- init
      function init() {
        cacheElements();
        document.documentElement.lang = state.lang;
        renderStaticText();

        els.loginForm.addEventListener("submit", handleLogin);
        els.loginToggle.addEventListener("click", () => {
          const hidden = els.loginPassword.type === "password";
          els.loginPassword.type = hidden ? "text" : "password";
          els.loginToggle.textContent = hidden ? t("login.hide") : t("login.show");
        });
        els.logoutButton.addEventListener("click", handleLogout);
        els.refreshButton.addEventListener("click", async event => {
          await run(event.currentTarget, async () => {
            state.profile = null;
            await refreshPlayer();
            await loadCatalog();
            activateTab(state.activeTab);
          });
        });
        on(document, "[data-lang]", "click", event => setLanguage(event.currentTarget.dataset.lang));
        on(document, "[data-theme-toggle]", "click", toggleColorScheme);
        window.addEventListener("storage", event => {
          if (event.key === STORAGE.theme) {
            const meta = $('meta[name="color-scheme"]');
            if (meta) meta.content = (event.newValue === "light" || event.newValue === "dark") ? event.newValue : "light dark";
          }
        });
        writeStorage("m7-console-login", null);
        try { sessionStorage.removeItem("m7-console-token"); } catch {}
        const submit = $("button[type=submit]", els.loginForm);
        submit.disabled = true;
        restoreSession().finally(() => { submit.disabled = false; });
      }

""";
    }
}
