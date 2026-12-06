namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string HandbookModule()
    {
        return """
      // ============================================================ handbook
      const handbookState = {
        section: "Avatar",
        query: "",
        targetUid: "",
        catalog: null,
        accounts: [],
        error: ""
      };

      registerModule({
        id: "handbook",
        icon: ICONS.handbook,
        async load({ params }) {
          if (params.section) handbookState.section = params.section;
          if (params.q !== undefined) handbookState.query = params.q;
          if (params.uid) handbookState.targetUid = String(params.uid);
          handbookState.error = "";
          try {
            const [cat, accData] = await Promise.all([
              api("/admin/api/handbook/catalog", { query: { section: handbookState.section, q: handbookState.query, limit: 250 } }),
              accountsState.loaded ? Promise.resolve({ accounts: accountsState.list }) : api("/admin/api/accounts")
            ]);
            handbookState.catalog = cat;
            handbookState.accounts = accData.accounts || [];
            if (!handbookState.targetUid && handbookState.accounts.length) {
              const firstOnline = handbookState.accounts.find(a => a.online) || handbookState.accounts[0];
              handbookState.targetUid = String(firstOnline.uid);
            }
          } catch (error) {
            handbookState.error = errorMessage(error);
          }
        },
        render(root) {
          renderHandbook(root);
        }
      });

      function renderHandbook(root) {
        const cat = handbookState.catalog;
        const sections = cat?.sections || [];

        root.innerHTML = String(html`
          <section class="panel">
            <div class="panel-head">
              <div>
                <h3>全量游戏资源图鉴与一键投递台</h3>
                <span class="muted small">支持 Handbook 多语言文件与服务端内存资源表双源解析 · 在线与离线账号均可一键发放养成</span>
              </div>
              <div class="row">
                <label class="row small">
                  <span class="muted">投递目标 UID：</span>
                  <select id="hb-target-select" class="inline-select">
                    ${handbookState.accounts.map(a => option(a.uid, `${a.username} (UID ${a.uid}${a.online ? " · 在线" : " · 离线"})`, handbookState.targetUid))}
                  </select>
                  <input id="hb-target-uid" type="number" min="1" style="width:96px" value="${handbookState.targetUid}" placeholder="UID">
                </label>
              </div>
            </div>
            <div class="toolbar">
              <select id="hb-section" aria-label="${t("handbook.section")}">
                ${sections.map(s => option(s.id, `${s.title} (${fmt.number(s.count)})`, handbookState.section))}
              </select>
              <input id="hb-search" type="search" placeholder="输入中文/英文名称、ID 或标签实时检索…" value="${handbookState.query}">
              <span class="muted small" id="hb-meta"></span>
            </div>
            <div id="hb-results"></div>
          </section>`);

        renderHandbookResults();

        const syncUid = val => {
          handbookState.targetUid = String(val || "").trim();
          const sel = $("#hb-target-select", root);
          const inp = $("#hb-target-uid", root);
          if (inp && inp.value !== handbookState.targetUid) inp.value = handbookState.targetUid;
          if (sel) sel.value = handbookState.accounts.some(a => String(a.uid) === handbookState.targetUid) ? handbookState.targetUid : "";
        };
        $("#hb-target-select", root)?.addEventListener("change", ev => syncUid(ev.currentTarget.value));
        $("#hb-target-uid", root)?.addEventListener("input", ev => syncUid(ev.currentTarget.value));

        const fetchEntries = async () => {
          try {
            handbookState.catalog = await api("/admin/api/handbook/catalog", {
              query: { section: handbookState.section, q: handbookState.query, limit: 250 }
            });
            handbookState.error = "";
          } catch (error) {
            handbookState.error = errorMessage(error);
          }
          renderHandbookResults();
        };

        $("#hb-section", root).addEventListener("change", ev => {
          handbookState.section = ev.currentTarget.value;
          fetchEntries();
        });
        $("#hb-search", root).addEventListener("input", debounce(ev => {
          handbookState.query = ev.target.value;
          fetchEntries();
        }, 150));
      }

      function renderHandbookResults() {
        const host = $("#hb-results");
        const meta = $("#hb-meta");
        if (!host) return;
        if (handbookState.error) {
          host.innerHTML = String(html`<div class="empty bad">${handbookState.error}</div>`);
          return;
        }

        const cat = handbookState.catalog;
        const entries = cat?.entries || [];
        if (meta) meta.textContent = cat ? `显示 ${entries.length} / 匹配 ${fmt.number(cat.total)} 条（数据源：${cat.language}）` : "";
        if (!entries.length) {
          host.innerHTML = String(emptyState(t("common.no_results")));
          return;
        }

        const sec = handbookState.section;
        host.innerHTML = String(html`
          <div class="table-wrap">
            <table>
              <thead><tr><th class="w-md">编号 ID</th><th>名称</th><th>附加信息</th><th class="w-actions">快捷操作</th></tr></thead>
              <tbody>
                ${entries.map(e => html`
                  <tr>
                    <td class="mono">${e.id}</td>
                    <td><strong>${e.name}</strong></td>
                    <td class="muted small">${e.detail || "-"}</td>
                    <td class="row-actions">
                      ${renderHandbookRowActions(sec, e)}
                      <button class="btn ghost small" type="button" data-hb-copy="${e.id}">${t("common.copy")}</button>
                    </td>
                  </tr>`)}
              </tbody>
            </table>
          </div>`);

        on(host, "[data-hb-copy]", "click", ev => copyText(ev.currentTarget.dataset.hbCopy));
        on(host, "[data-hb-mail]", "click", ev => {
          const id = Number(ev.currentTarget.dataset.hbMail);
          mailState.attachments.push({ item_id: id, count: 1, level: 1, rank: 0, promotion: 0, talent_level: 0 });
          toast(`已将 #${id} 加入邮件附件草稿`, "good");
        });
        on(host, "[data-hb-gm]", "click", async ev => {
          const uid = Number(handbookState.targetUid);
          if (!uid) { toast("请先在右上角选择或输入目标玩家 UID", "bad"); return; }
          const payload = JSON.parse(ev.currentTarget.dataset.hbGm);
          await run(ev.currentTarget, async () => {
            const res = await api(`/admin/api/players/${uid}/gm`, { method: "POST", body: payload });
            if (accountsState.player.uid === uid) accountsState.player = { uid: null, data: null, loading: false, error: "" };
            return res;
          }, res => res?.message || t("common.done"));
        });
        on(host, "[data-hb-workshop-relic]", "click", ev => {
          const uid = Number(handbookState.targetUid);
          const relicId = ev.currentTarget.dataset.hbWorkshopRelic;
          gmWorkshopState.relicId = String(relicId);
          if (uid) navigate("accounts", { id: uid, tab: "gm" });
          else toast(`已选中遗器 #${relicId}，请在账号 GM 工坊中定制词条`, "good");
        });
        on(host, "[data-hb-cmd]", "click", ev => {
          const uid = Number(handbookState.targetUid);
          commandsState.text = ev.currentTarget.dataset.hbCmd;
          if (uid) commandsState.target = String(uid);
          navigate("commands", uid ? { target: uid } : {});
        });
      }

      function renderHandbookRowActions(sec, e) {
        const json = obj => JSON.stringify(obj);
        if (sec === "Avatar") {
          return html`
            <button class="btn primary small" type="button" data-hb-gm="${json({ action: "unlock_avatar", avatar_id: e.id, auto_max: true })}">解锁并满配</button>
            <button class="btn ghost small" type="button" data-hb-gm="${json({ action: "build_avatar_relics", avatar_id: e.id, auto_equip: true })}">毕业6件套</button>`;
        }
        if (sec === "LightCone") {
          return html`
            <button class="btn primary small" type="button" data-hb-gm="${json({ action: "grant_item", item_id: e.id, count: 1, level: 80, rank: 5 })}">发满叠满级</button>
            <button class="btn ghost small" type="button" data-hb-mail="${e.id}">${t("handbook.to_mail")}</button>`;
        }
        if (sec === "Relic") {
          return html`
            <button class="btn primary small" type="button" data-hb-workshop-relic="${e.id}">定制词条</button>
            <button class="btn ghost small" type="button" data-hb-gm="${json({ action: "craft_relic", item_id: e.id, level: 15, count: 1 })}">随机+15</button>`;
        }
        if (sec === "Item") {
          return html`
            <button class="btn primary small" type="button" data-hb-gm="${json({ action: "grant_item", item_id: e.id, count: 100 })}">发 ×100</button>
            <button class="btn ghost small" type="button" data-hb-mail="${e.id}">${t("handbook.to_mail")}</button>`;
        }
        if (sec === "MainMission") {
          return html`
            <button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/mission start ${e.id}` })}">跳至此章</button>
            <button class="btn ghost small" type="button" data-hb-gm="${json({ action: "run_command", command: `/mission finishmain ${e.id}` })}">直接完成</button>`;
        }
        if (sec === "SubMission") {
          return html`<button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/mission finish ${e.id}` })}">完成子任务</button>`;
        }
        if (sec === "SceneEntrance") {
          return html`<button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/scene change ${e.id}` })}">传送入口</button>`;
        }
        if (sec === "StageId") {
          return html`<button class="btn ghost small" type="button" data-hb-cmd="/debug specific ${e.id}">进战斗</button>`;
        }
        if (sec === "CurrencyWarRole") {
          return html`<button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/grid role ${e.id} 3` })}">发3星棋子</button>`;
        }
        if (sec === "CurrencyWarEquipment") {
          return html`<button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/grid equip ${e.id}` })}">发装备</button>`;
        }
        if (sec === "CurrencyWarConsumable") {
          return html`<button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/grid consumable ${e.id} 1` })}">发消耗品</button>`;
        }
        if (sec === "CurrencyWarOrb") {
          return html`<button class="btn primary small" type="button" data-hb-gm="${json({ action: "run_command", command: `/grid orb ${e.id}` })}">发宝珠</button>`;
        }
        return html`<button class="btn ghost small" type="button" data-hb-cmd="${e.id}">填入命令台</button>`;
      }

""";
    }
}
