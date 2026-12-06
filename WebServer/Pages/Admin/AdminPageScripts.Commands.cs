namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string CommandsModule()
    {
        return """
      // ============================================================ commands
      const BUILTIN_MACROS = [
        { name: "新号开荒满配", hint: "70级 + 全角色满级满魂满行迹 + 全材料", lines: "/setlevel 70\n/giveall avatar l80 r6\n/avatar talent -1 10\n/giveall material x999" },
        { name: "资源补给大礼包", hint: "星琼16000 + 专票通票各100 + 信用点500万", lines: "/give 1 x16000\n/give 102 x100\n/give 101 x100\n/give 2 x5000000" },
        { name: "剧情卡关一键自检修复", hint: "修复停滞主线并列出进行中任务", lines: "/mission repair\n/mission running -all" },
        { name: "当前地图全解谜与回满", hint: "开启当前场景全部机关并补满秘技点与生命", lines: "/scene unlockall\n/scene unlockallgroup\n/lineup heal\n/lineup mp 5" },
        { name: "全玩法进度解锁", hint: "模拟宇宙 + 忘却虚构末日 + 货币战争 + 教程", lines: "/unlockall challenge\n/unlockall grid\n/unlockall quest" }
      ];

      const commandsState = {
        catalog: null,
        sessions: [],
        target: "",
        checkedTargets: new Set(),
        allOnline: false,
        text: "",
        history: [],
        macros: [],
        output: [],
        filter: "",
        category: "",
        selected: null,
        sigIndex: 0,
        slotValues: []
      };

      try {
        commandsState.history = JSON.parse(readStorage(STORAGE.history) || "[]");
        if (!Array.isArray(commandsState.history)) commandsState.history = [];
        commandsState.macros = JSON.parse(readStorage("m7-admin-macros") || "[]");
        if (!Array.isArray(commandsState.macros)) commandsState.macros = [];
      } catch {
        commandsState.history = [];
        commandsState.macros = [];
      }

      registerModule({
        id: "commands",
        icon: ICONS.commands,
        async load({ force, params }) {
          if (!commandsState.catalog || force) commandsState.catalog = (await api("/admin/api/commands/catalog")).commands || [];
          await refreshCommandSessions();
          if (params.target) {
            commandsState.target = String(params.target);
            commandsState.allOnline = false;
          }
          if (!commandsState.selected && commandsState.catalog.length) {
            commandsState.selected = commandsState.catalog[0].name;
            resetBuilderSlots();
          }
        },
        render(root) {
          renderCommands(root);
        }
      });

      function resetBuilderSlots() {
        const cmd = (commandsState.catalog || []).find(c => c.name === commandsState.selected);
        const sig = cmd?.signatures?.[commandsState.sigIndex] || cmd?.signatures?.[0];
        commandsState.slotValues = (sig?.parameters || []).map(() => "");
      }

      async function refreshCommandSessions() {
        try {
          commandsState.sessions = ((await api("/admin/api/sessions")).sessions || []).filter(session => session.has_player);
        } catch {
          commandsState.sessions = [];
        }
      }

      function renderCommands(root) {
        const categories = [...new Set((commandsState.catalog || []).map(c => c.category).filter(Boolean))];
        const allMacros = [...commandsState.macros, ...BUILTIN_MACROS];

        root.innerHTML = String(html`
          <div class="split console-split">
            <section class="panel console-panel">
              <div class="panel-head">
                <h3>GM 指令与批量宏执行台</h3>
                <div class="row">
                  <button class="btn ghost small" type="button" id="cmd-save-macro">存为自定义宏</button>
                  <button class="btn ghost small" type="button" id="cmd-refresh-sessions">${t("common.refresh")}</button>
                  <button class="btn ghost small" type="button" id="cmd-clear">${t("commands.clear_output")}</button>
                </div>
              </div>
              <div class="panel-body stack">
                <div class="row space-between">
                  ${toggleSwitch("cmd-all-online", commandsState.allOnline, `对全部在线玩家执行 (${commandsState.sessions.length} 人)`)}
                  <span class="muted small">支持多行宏或分号分隔（最多 12 条）· Ctrl+Enter 立即执行</span>
                </div>

                <div id="cmd-single-targets" class="${commandsState.allOnline ? "hidden" : ""} stack">
                  <div class="input-row">
                    <label class="field compact grow">
                      <span>指定目标 UID（支持逗号分隔多个在线 UID，留空为无目标控制台命令）</span>
                      <input id="cmd-target" placeholder="如 10001, 10002" value="${commandsState.target}">
                    </label>
                    <label class="field compact grow">
                      <span>快速点选在线玩家</span>
                      <select id="cmd-target-select">
                        ${option("", t("commands.pick_player"), "")}
                        ${commandsState.sessions.map(s => option(s.uid, `${s.nickname || t("common.no_nickname")} (UID ${s.uid} · Lv.${s.level})`, commandsState.target))}
                      </select>
                    </label>
                  </div>
                </div>

                <div>
                  <div class="section-title" style="margin-bottom:6px">预设与自定义指令宏（点击载入）</div>
                  <div class="chip-list">
                    ${allMacros.map((m, idx) => html`
                      <span class="chip clickable" data-load-macro="${idx}" title="${m.hint || m.lines}">
                        ${m.name}
                        ${idx < commandsState.macros.length ? html`<button type="button" class="chip-remove" data-del-macro="${idx}">&times;</button>` : ""}
                      </span>`)}
                  </div>
                </div>

                <form id="cmd-form" class="stack">
                  <textarea id="cmd-input" class="mono" rows="3" spellcheck="false" placeholder="/give 1 x1600&#10;/avatar level -1 80">${commandsState.text}</textarea>
                  <div class="row space-between">
                    <span class="muted small">${t("commands.hint")}</span>
                    <button class="btn primary" type="submit">${commandsState.allOnline ? `对全部在线执行 (${commandsState.sessions.length})` : t("commands.run")}</button>
                  </div>
                </form>

                <div id="cmd-output" class="console-output" aria-live="polite">${renderCommandOutput()}</div>
              </div>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>结构化指令手册与参数构造器</h3>
                ${chip(t("commands.count", { count: (commandsState.catalog || []).length }), "subtle")}
              </div>
              <div class="panel-body stack">
                <div class="input-row">
                  <select id="cmd-cat" class="inline-select">
                    ${option("", "全部分类", commandsState.category)}
                    ${categories.map(cat => option(cat, cat, commandsState.category))}
                  </select>
                  <input id="cmd-filter" type="search" placeholder="${t("commands.filter_placeholder")}" value="${commandsState.filter}">
                </div>
                <div id="cmd-catalog" class="catalog-list">${renderCommandCatalog()}</div>
                <div id="cmd-detail">${renderCommandDetail()}</div>
              </div>
            </section>
          </div>`);

        const input = $("#cmd-input", root);
        const targetInput = $("#cmd-target", root);
        const targetSelect = $("#cmd-target-select", root);

        $("#cmd-all-online", root).addEventListener("change", ev => {
          commandsState.allOnline = ev.currentTarget.checked;
          renderCommands(root);
        });
        targetInput?.addEventListener("input", () => {
          commandsState.target = targetInput.value.trim();
        });
        targetSelect?.addEventListener("change", () => {
          if (!targetSelect.value) return;
          const existing = parseUidList(commandsState.target);
          if (!existing.includes(Number(targetSelect.value))) existing.push(Number(targetSelect.value));
          commandsState.target = existing.join(", ");
          targetInput.value = commandsState.target;
        });
        input.addEventListener("input", () => commandsState.text = input.value);
        input.addEventListener("keydown", ev => {
          if (ev.key === "Enter" && (ev.ctrlKey || ev.metaKey)) {
            ev.preventDefault();
            executeCommand($("#cmd-form button[type=submit]", root));
          }
        });
        $("#cmd-form", root).addEventListener("submit", ev => {
          ev.preventDefault();
          executeCommand($("button[type=submit]", ev.currentTarget));
        });
        $("#cmd-clear", root).addEventListener("click", () => {
          commandsState.output = [];
          $("#cmd-output", root).innerHTML = String(renderCommandOutput());
        });
        $("#cmd-refresh-sessions", root).addEventListener("click", async ev => {
          await run(ev.currentTarget, async () => {
            await refreshCommandSessions();
            renderCommands(root);
          });
        });
        $("#cmd-save-macro", root).addEventListener("click", async () => {
          const lines = commandsState.text.trim();
          if (!lines) { toast("请先在指令框中输入至少一条指令", "bad"); return; }
          const name = await confirmDialog({ title: "保存为自定义 GM 宏", input: true, inputLabel: "宏名称", placeholder: "如：深渊测试环境准备", confirmLabel: "保存" });
          if (!name) return;
          commandsState.macros = [{ name: String(name).trim(), lines }, ...commandsState.macros.filter(m => m.name !== String(name).trim())].slice(0, 20);
          writeStorage("m7-admin-macros", JSON.stringify(commandsState.macros));
          renderCommands(root);
        });
        on(root, "[data-load-macro]", "click", ev => {
          if (ev.target.closest("[data-del-macro]")) return;
          const m = allMacros[Number(ev.currentTarget.dataset.loadMacro)];
          if (!m) return;
          commandsState.text = m.lines;
          input.value = m.lines;
          input.focus();
        });
        on(root, "[data-del-macro]", "click", ev => {
          ev.stopPropagation();
          commandsState.macros.splice(Number(ev.currentTarget.dataset.delMacro), 1);
          writeStorage("m7-admin-macros", JSON.stringify(commandsState.macros));
          renderCommands(root);
        });
        $("#cmd-cat", root).addEventListener("change", ev => {
          commandsState.category = ev.currentTarget.value;
          $("#cmd-catalog", root).innerHTML = String(renderCommandCatalog());
          bindCommandCatalog(root);
        });
        $("#cmd-filter", root).addEventListener("input", ev => {
          commandsState.filter = ev.currentTarget.value;
          $("#cmd-catalog", root).innerHTML = String(renderCommandCatalog());
          bindCommandCatalog(root);
        });

        bindCommandCatalog(root);
        bindCommandDetail(root);
      }

      function renderCommandOutput() {
        if (!commandsState.output.length) return emptyState(t("commands.no_output"));
        return html`${commandsState.output.map(entry => html`
          <div class="console-entry ${entry.ok ? "" : "bad"}">
            <div class="console-line"><span class="console-time">${entry.time}</span><span class="console-prompt">&gt;</span><span class="console-command">${entry.command}</span>${entry.target ? chip(entry.target, "subtle") : ""}</div>
            <pre class="console-result">${entry.output}</pre>
          </div>`)}`;
      }

      async function executeCommand(button) {
        const rawText = commandsState.text.trim();
        if (!rawText) { toast(t("commands.empty"), "bad"); return; }
        const lines = rawText.split(/[\r\n;；]+/).map(s => s.trim()).filter(Boolean);
        const uids = parseUidList(commandsState.target);
        const time = new Date().toLocaleTimeString(state.lang, { hour12: false });

        await run(button, async () => {
          try {
            if (!commandsState.allOnline && lines.length === 1 && uids.length <= 1) {
              const target = uids[0] || null;
              const data = await api("/admin/api/commands", { method: "POST", body: { command: lines[0], target_uid: target } });
              commandsState.output.push({ command: lines[0], target: target ? `@${target}` : "", output: data.output || t("commands.no_result"), ok: true, time });
            } else {
              const batch = await api("/admin/api/commands/batch", {
                method: "POST",
                body: { commands: lines, target_uids: uids, all_online: commandsState.allOnline }
              });
              const summary = (batch.results || []).map(r => `[UID ${r.uid}${r.nickname ? " " + r.nickname : ""} · ${r.ok ? "OK" : "FAIL"}]\n${r.output}`).join("\n\n");
              commandsState.output.push({
                command: lines.join(" ; "),
                target: commandsState.allOnline ? `全服在线(${batch.total})` : `批量(${batch.total})`,
                output: summary || t("commands.no_result"),
                ok: batch.failed === 0,
                time
              });
            }
          } catch (error) {
            commandsState.output.push({ command: lines.join(" ; "), target: "", output: errorMessage(error), ok: false, time });
            throw error;
          } finally {
            const host = $("#cmd-output");
            if (host) {
              host.innerHTML = String(renderCommandOutput());
              host.scrollTop = host.scrollHeight;
            }
          }
        });
      }

      function filteredCatalog() {
        const query = commandsState.filter.trim().toLowerCase();
        const cat = commandsState.category;
        return (commandsState.catalog || []).filter(command => {
          if (cat && command.category !== cat) return false;
          if (!query) return true;
          return [command.name, command.category, command.description, command.permission, ...(command.aliases || []), ...(command.subcommands || [])]
            .join(" ").toLowerCase().includes(query);
        });
      }

      function renderCommandCatalog() {
        const commands = filteredCatalog();
        if (!commands.length) return emptyState(t("common.no_results"));
        return html`${commands.map(command => html`
          <button type="button" class="catalog-item ${commandsState.selected === command.name ? "active" : ""}" data-command="${command.name}">
            <span class="mono">/${command.name}</span>
            <span class="muted small">${(command.description || "").split("\n")[0]}</span>
            ${chip(command.category || (command.permission || t("commands.public")), "subtle")}
          </button>`)}`;
      }

      function buildConstructedLine(sig) {
        if (!sig) return "";
        const parts = [sig.prefix];
        const vals = commandsState.slotValues || [];
        (sig.parameters || []).forEach((slot, idx) => {
          const v = String(vals[idx] ?? "").trim();
          if (v) parts.push(v);
        });
        return parts.join(" ");
      }

      function renderCommandDetail() {
        const command = (commandsState.catalog || []).find(item => item.name === commandsState.selected);
        if (!command) return html`<div class="muted small">${t("commands.pick_command")}</div>`;
        const sigs = command.signatures || [];
        const sig = sigs[commandsState.sigIndex] || sigs[0];
        const preview = buildConstructedLine(sig);

        return html`
          <div class="command-detail">
            <div class="row space-between">
              <div>
                <strong class="mono">/${command.name}</strong>
                ${command.category ? html` ${chip(command.category, "accent")}` : ""}
              </div>
              <span class="muted small">${command.permission || t("commands.public")}</span>
            </div>
            <p class="pre-wrap small muted">${command.description}</p>

            ${sigs.length > 1 ? html`
              <label class="field compact">
                <span>选择子指令语法模板 (${sigs.length})</span>
                <select id="cb-sig-select">
                  ${sigs.map((s, idx) => option(idx, s.raw_usage, commandsState.sigIndex))}
                </select>
              </label>` : (sig ? html`<code class="usage">${sig.raw_usage}</code>` : "")}

            ${sig?.parameters?.length ? html`
              <div class="form-grid" style="margin-top:4px">
                ${sig.parameters.map((slot, idx) => html`
                  <label class="field compact">
                    <span>${slot.optional ? `[${slot.name}]` : `<${slot.name}>`}${slot.handbook_section ? html` <span class="muted">· 图鉴检索</span>` : ""}</span>
                    ${slot.choices?.length ? html`
                      <select data-cb-slot="${idx}">
                        ${slot.optional ? option("", "（可省略）", commandsState.slotValues[idx] || "") : ""}
                        ${slot.choices.map(ch => option(ch, ch, commandsState.slotValues[idx] || ""))}
                      </select>` : slot.handbook_section ? html`
                      <div class="picker">
                        <input data-cb-slot="${idx}" data-cb-hb="${slot.handbook_section}" autocomplete="off" placeholder="输入名称或 ID 搜索…" value="${commandsState.slotValues[idx] || ""}">
                        <div class="picker-list hidden" data-cb-list="${idx}"></div>
                      </div>` : html`
                      <input data-cb-slot="${idx}" placeholder="${slot.name}" value="${commandsState.slotValues[idx] || ""}">`}
                  </label>`)}
              </div>` : ""}

            <div class="row space-between" style="padding:7px 10px;border:1px solid var(--line);border-radius:6px;background:var(--bg)">
              <code id="cb-preview" class="mono">${preview}</code>
              <div class="row">
                <button class="btn ghost small" type="button" id="cb-append">追加到宏编辑框</button>
                <button class="btn primary small" type="button" id="cb-run-now">立即执行</button>
              </div>
            </div>
          </div>`;
      }

      function bindCommandCatalog(root) {
        on(root, "[data-command]", "click", event => {
          commandsState.selected = event.currentTarget.dataset.command;
          commandsState.sigIndex = 0;
          resetBuilderSlots();
          for (const item of $$("[data-command]", root)) item.classList.toggle("active", item === event.currentTarget);
          $("#cmd-detail", root).innerHTML = String(renderCommandDetail());
          bindCommandDetail(root);
        });
      }

      function bindCommandDetail(root) {
        const detailHost = $("#cmd-detail", root);
        if (!detailHost) return;
        const command = (commandsState.catalog || []).find(item => item.name === commandsState.selected);
        const sig = command?.signatures?.[commandsState.sigIndex] || command?.signatures?.[0];

        const syncPreview = () => {
          const el = $("#cb-preview", detailHost);
          if (el) el.textContent = buildConstructedLine(sig);
        };

        $("#cb-sig-select", detailHost)?.addEventListener("change", ev => {
          commandsState.sigIndex = Number(ev.currentTarget.value) || 0;
          resetBuilderSlots();
          detailHost.innerHTML = String(renderCommandDetail());
          bindCommandDetail(root);
        });

        on(detailHost, "[data-cb-slot]", "input", ev => {
          commandsState.slotValues[Number(ev.currentTarget.dataset.cbSlot)] = ev.currentTarget.value;
          syncPreview();
        });
        on(detailHost, "[data-cb-slot]", "change", ev => {
          commandsState.slotValues[Number(ev.currentTarget.dataset.cbSlot)] = ev.currentTarget.value;
          syncPreview();
        });

        for (const hbInput of $$("[data-cb-hb]", detailHost)) {
          const idx = Number(hbInput.dataset.cbSlot);
          const listEl = $(`[data-cb-list="${idx}"]`, detailHost);
          bindHandbookPicker(detailHost, hbInput, listEl, hbInput.dataset.cbHb, pickedId => {
            commandsState.slotValues[idx] = pickedId;
            syncPreview();
          });
        }

        $("#cb-append", detailHost)?.addEventListener("click", () => {
          const line = buildConstructedLine(sig);
          if (!line) return;
          const input = $("#cmd-input", root);
          commandsState.text = commandsState.text.trim() ? `${commandsState.text.trim()}\n${line}` : line;
          if (input) { input.value = commandsState.text; input.focus(); }
        });

        $("#cb-run-now", detailHost)?.addEventListener("click", ev => {
          const line = buildConstructedLine(sig);
          if (!line) return;
          commandsState.text = line;
          const input = $("#cmd-input", root);
          if (input) input.value = line;
          executeCommand(ev.currentTarget);
        });
      }

""";
    }
}
