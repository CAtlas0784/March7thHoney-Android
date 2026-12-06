namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string WorkshopModule()
    {
        return """
      // ===================================================== player gm workshop
      const gmWorkshopState = {
        gameData: null,
        assetTab: "avatars",
        assetSearch: "",
        relicId: "",
        relicMain: 1,
        relicLevel: 15,
        relicCount: 1,
        relicSubs: [{ id: 8, count: 2 }, { id: 9, count: 3 }, { id: 7, count: 2 }, { id: 5, count: 2 }],
        unlockAvatarId: "",
        unlockAutoMax: true,
        recAvatarId: "",
        grantItemId: "",
        grantCount: 1,
        grantLevel: 80,
        grantRank: 5,
        missionId: "",
        lastOutput: ""
      };

      const ADMIN_RELIC_PRESETS = [
        { label: "双暴输出", props: ["CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "AttackAddedRatio"], rolls: [3, 3, 2, 1] },
        { label: "生命双暴", props: ["CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "HPAddedRatio"], rolls: [3, 3, 2, 1] },
        { label: "高速击破", props: ["SpeedDelta", "BreakDamageAddedRatioBase", "AttackAddedRatio", "StatusResistanceBase"], rolls: [4, 3, 1, 1] },
        { label: "生存高速辅助", props: ["SpeedDelta", "StatusResistanceBase", "HPAddedRatio", "DefenceAddedRatio"], rolls: [4, 2, 2, 1] }
      ];

      async function ensureAdminGameData() {
        if (gmWorkshopState.gameData) return gmWorkshopState.gameData;
        gmWorkshopState.gameData = await api("/admin/api/gamedata");
        if (!gmWorkshopState.relicId && gmWorkshopState.gameData?.relics?.length) {
          gmWorkshopState.relicId = String(gmWorkshopState.gameData.relics[0].relic_id);
        }
        return gmWorkshopState.gameData;
      }

      async function runPlayerGm(uid, button, payload, refreshAfter = true) {
        return await run(button, async () => {
          const res = await api(`/admin/api/players/${uid}/gm`, { method: "POST", body: payload });
          gmWorkshopState.lastOutput = res.message || "";
          if (refreshAfter) ensurePlayerDetail(uid, true);
          return res;
        }, res => res?.message || t("common.done"));
      }

      function renderAccountGmWorkshopTab(account) {
        const player = accountsState.player;
        if (player.uid !== account.uid || (!player.data && !player.loading && !player.error)) {
          ensurePlayerDetail(account.uid);
          ensureAdminGameData().then(() => {
            if (accountsState.tab === "gm" && accountsState.selectedUid === account.uid) renderAccountEditor();
          });
          return loadingState();
        }
        if (!gmWorkshopState.gameData) {
          ensureAdminGameData().then(() => {
            if (accountsState.tab === "gm" && accountsState.selectedUid === account.uid) renderAccountEditor();
          });
        }
        if (player.loading) return loadingState();
        const d = player.data || {};
        const online = Boolean(d.online || account.online);

        return html`
          <div class="stack" id="gm-workshop-root">
            <div class="notice ${online ? "good" : ""}">
              <strong>${online ? "实时在线双工模式" : "离线存档直改模式"}</strong>：${online
                ? "当前玩家在线，所有养成、遗器、货币、剧情诊断与玩法指令均实时同步至客户端。"
                : "当前玩家不在线，数值货币、角色解锁满配、定制/毕业遗器、发放光锥物品、背包清理与卡死脱困将直接安全写入数据库存档。"}
            </div>

            ${gmWorkshopState.lastOutput ? html`<pre class="usage">${gmWorkshopState.lastOutput}</pre>` : ""}

            <section class="panel">
              <div class="panel-head">
                <h4>数值、货币与安全脱困（在线 + 离线通用）</h4>
                <button class="btn danger small" type="button" id="gm-unstuck">一键脱困回黑塔空间站</button>
              </div>
              <form id="gm-values-form" class="panel-body form-grid">
                <label class="field compact"><span>开拓等级 (1-70)</span><input id="gmv-lv" type="number" min="1" max="70" value="${d.level || 1}"></label>
                <label class="field compact"><span>均衡等级 (0-6)</span><input id="gmv-wlv" type="number" min="0" max="6" value="${d.world_level ?? 0}"></label>
                <label class="field compact"><span>星琼</span><input id="gmv-hcoin" type="number" min="0" value="${d.hcoin ?? 0}"></label>
                <label class="field compact"><span>古老梦华</span><input id="gmv-mcoin" type="number" min="0" value="${d.mcoin ?? 0}"></label>
                <label class="field compact"><span>信用点</span><input id="gmv-scoin" type="number" min="0" value="${d.scoin ?? 0}"></label>
                <label class="field compact"><span>开拓力 / 后备</span>
                  <div class="input-row">
                    <input id="gmv-stam" type="number" min="0" max="2400" value="${d.stamina ?? 240}">
                    <input id="gmv-res" type="number" min="0" max="2400" value="${Math.round(d.stamina_reserve ?? 0)}">
                  </div>
                </label>
                <div class="actions wide">
                  <button class="btn primary small" type="submit">保存数值与货币</button>
                  <button class="btn ghost small" type="button" id="gm-max-currencies">一键满资源预设</button>
                </div>
              </form>
            </section>

            <section class="panel">
              <div class="panel-head"><h4>角色解锁、养成与毕业配装（在线 + 离线通用）</h4></div>
              <div class="panel-body stack">
                <div class="form-grid">
                  <label class="field compact">
                    <span>搜索解锁角色（Handbook 检索）</span>
                    <div class="picker">
                      <input id="gm-av-id" autocomplete="off" placeholder="输入角色中文名或 ID…" value="${gmWorkshopState.unlockAvatarId}">
                      <div id="gm-av-list" class="picker-list hidden"></div>
                    </div>
                  </label>
                  <div class="field compact" style="justify-content:flex-end">
                    <div class="row">
                      <label class="check-row"><input id="gm-av-automax" type="checkbox" ${gmWorkshopState.unlockAutoMax ? "checked" : ""}><span>同步拉满 Lv80·满魂·满行迹</span></label>
                      <button class="btn primary small" type="button" id="gm-av-unlock">解锁角色</button>
                    </div>
                  </div>
                </div>
                <div class="input-row">
                  <div class="picker grow">
                    <input id="gm-rec-av" autocomplete="off" placeholder="选择已拥有角色生成并穿戴 +15 推荐毕业 6 件套遗器…" value="${gmWorkshopState.recAvatarId}">
                    <div id="gm-rec-list" class="picker-list hidden"></div>
                  </div>
                  <button class="btn primary small" type="button" id="gm-craft-6pc">一键穿戴毕业 6 件遗器</button>
                </div>
                <div class="actions">
                  <button class="btn ghost small" type="button" data-gm-quick='{"action":"upgrade_avatar","avatar_id":-1,"mode":"max"}'>全员已拥有角色满级满魂满行迹</button>
                  <button class="btn ghost small" type="button" data-gm-quick='{"action":"upgrade_equipment","unique_id":-1,"level":80,"rank":5}'>全部穿戴中光锥满级满叠影</button>
                </div>
              </div>
            </section>

            <section class="panel" id="gm-relic-studio">
              ${renderAdminRelicStudio()}
            </section>

            <section class="panel">
              <div class="panel-head"><h4>物品 / 光锥发放与背包清理（在线 + 离线通用）</h4></div>
              <div class="panel-body stack">
                <div class="form-grid">
                  <label class="field compact wide">
                    <span>搜索物品或光锥（Handbook 检索）</span>
                    <div class="picker">
                      <input id="gm-item-id" autocomplete="off" placeholder="输入光锥/材料/货币名称或 ID…" value="${gmWorkshopState.grantItemId}">
                      <div id="gm-item-list" class="picker-list hidden"></div>
                    </div>
                  </label>
                  <label class="field compact"><span>数量</span><input id="gm-item-cnt" type="number" min="1" max="9999999" value="${gmWorkshopState.grantCount}"></label>
                  <div class="input-row">
                    <label class="field compact"><span>光锥等级</span><input id="gm-item-lv" type="number" min="1" max="80" value="${gmWorkshopState.grantLevel}"></label>
                    <label class="field compact"><span>叠影(1-5)</span><input id="gm-item-rk" type="number" min="1" max="5" value="${gmWorkshopState.grantRank}"></label>
                  </div>
                  <div class="actions wide">
                    <button class="btn primary small" type="button" id="gm-item-grant">直接发放</button>
                    <button class="btn danger small" type="button" data-gm-quick='{"action":"clean_inventory","mode":"relic","level":80}'>清理未锁定未穿戴遗器</button>
                    <button class="btn danger small" type="button" data-gm-quick='{"action":"clean_inventory","mode":"equipment","level":80}'>清理未锁定未穿戴光锥</button>
                  </div>
                </div>
              </div>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h4>剧情任务诊断、批量全解锁与实时玩法控制台</h4>
                ${online ? chip("在线可用", "good") : chip("需玩家在线", "warn")}
              </div>
              <div class="panel-body stack">
                <div class="input-row">
                  <div class="picker grow">
                    <input id="gm-mission-id" autocomplete="off" placeholder="搜索主线任务名称或 ID…" value="${gmWorkshopState.missionId}">
                    <div id="gm-mission-list" class="picker-list hidden"></div>
                  </div>
                  <button class="btn primary small" type="button" id="gm-mission-start" ${online ? "" : "disabled"}>跳至/重开该章</button>
                  <button class="btn ghost small" type="button" id="gm-mission-finish" ${online ? "" : "disabled"}>完成该主线</button>
                </div>
                <div class="actions">
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/mission running -all">查看进行中任务</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/mission repair">修复停滞主线</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/mission pass">跳过当前子任务</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/mission next">推进下一剧情节点</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/giveall avatar l80 r6">全角色解锁满级满魂</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/giveall equipment l80 r5">全光锥满叠影</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/giveall material x999">全材料 ×999</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/unlockall challenge">解锁深渊三模式</button>
                  <button class="btn ghost small" type="button" ${online ? "" : "disabled"} data-gm-cmd="/unlockall grid">解锁货币战争</button>
                </div>
                ${d.gridfight_run ? html`
                  <div style="border-top:1px solid var(--line);padding-top:10px" class="stack">
                    <div class="row space-between">
                      <strong>货币战争实时对局中（S${d.gridfight_run.season} · 第${d.gridfight_run.chapter}-${d.gridfight_run.section}节 · 金币 ${d.gridfight_run.gold} · 生命 ${d.gridfight_run.hp}/${d.gridfight_run.max_hp}）</strong>
                      <div class="row">
                        <button class="btn ghost small" type="button" data-gm-cmd="/grid gold 100">金币 +100</button>
                        <button class="btn ghost small" type="button" data-gm-cmd="/grid exp 20">经验 +20</button>
                        <button class="btn ghost small" type="button" data-gm-cmd="/grid hp 50">回血 +50</button>
                      </div>
                    </div>
                  </div>` : ""}
              </div>
            </section>
          </div>`;
      }

      function adminMainGroupForRelic(relicId) {
        const gd = gmWorkshopState.gameData || {};
        const id = Number(relicId);
        const piece = (gd.relics || []).find(r => r.relic_id === id);
        if (piece && gd.main_groups?.[String(piece.main_group)]) return gd.main_groups[String(piece.main_group)];
        const slot = piece?.slot || (id >= 30000 && id <= 69999 ? (id % 10 || 3) : 3);
        return gd.main_groups?.[`5${slot}`] || Object.values(gd.main_groups || {})[0] || [];
      }

      function adminSubGroupForRelic(relicId) {
        const gd = gmWorkshopState.gameData || {};
        const id = Number(relicId);
        const piece = (gd.relics || []).find(r => r.relic_id === id);
        if (piece && gd.sub_groups?.[String(piece.sub_group)]) return gd.sub_groups[String(piece.sub_group)];
        return gd.sub_groups?.["5"] || Object.values(gd.sub_groups || {})[0] || [];
      }

      function renderAdminRelicStudio() {
        const rid = handbook.resolveId(gmWorkshopState.relicId) || Number(gmWorkshopState.relicId) || 0;
        const mains = adminMainGroupForRelic(rid);
        const subs = adminSubGroupForRelic(rid);
        const subMap = new Map(gmWorkshopState.relicSubs.map(s => [Number(s.id), Number(s.count)]));
        const totalRolls = gmWorkshopState.relicSubs.reduce((acc, s) => acc + (Number(s.count) || 0), 0);

        return html`
          <div class="panel-head">
            <h4>可视化自定义词条遗器工坊（在线 + 离线通用）</h4>
            <div class="chip-list">
              ${ADMIN_RELIC_PRESETS.map((p, idx) => html`<button type="button" class="chip clickable" data-adm-rl-preset="${idx}">${p.label}</button>`)}
            </div>
          </div>
          <div class="panel-body stack">
            <div class="form-grid">
              <label class="field compact wide">
                <span>遗器部件（输入套装/部位中文名或 ID 检索）</span>
                <div class="picker">
                  <input id="adm-rl-piece" autocomplete="off" value="${gmWorkshopState.relicId}" placeholder="如：学者、铁骑、61011…">
                  <div id="adm-rl-list" class="picker-list hidden"></div>
                </div>
              </label>
              <label class="field compact">
                <span>主词条</span>
                <select id="adm-rl-main">
                  ${mains.map(m => option(m.id, `${propLabel(m.prop)} (#${m.id})`, gmWorkshopState.relicMain))}
                </select>
              </label>
              <div class="input-row">
                <label class="field compact"><span>强化等级</span><input id="adm-rl-lv" type="number" min="0" max="15" value="${gmWorkshopState.relicLevel}"></label>
                <label class="field compact"><span>件数</span><input id="adm-rl-cnt" type="number" min="1" max="20" value="${gmWorkshopState.relicCount}"></label>
              </div>
            </div>
            <div class="small muted">副词条（已选 ${gmWorkshopState.relicSubs.length}/4 条 · 累计词条数 ${totalRolls}）</div>
            <div class="sub-grid">
              ${subs.map(s => {
                const rolls = subMap.get(s.id) || 0;
                return html`
                  <div class="sub-row ${rolls > 0 ? "selected" : ""}">
                    <span>${propLabel(s.prop)}</span>
                    <div class="stepper">
                      <button type="button" data-adm-sub-dec="${s.id}" ${rolls <= 0 ? "disabled" : ""}>-</button>
                      <span>${rolls}</span>
                      <button type="button" data-adm-sub-inc="${s.id}" ${(rolls === 0 && gmWorkshopState.relicSubs.length >= 4) || rolls >= 6 ? "disabled" : ""}>+</button>
                    </div>
                  </div>`;
              })}
            </div>
            <div class="actions">
              <button class="btn primary small" type="button" id="adm-rl-craft">铸造并发放遗器</button>
            </div>
          </div>`;
      }

      function bindAccountGmWorkshopTab(host, account) {
        const uid = account.uid;
        $("#gm-unstuck", host)?.addEventListener("click", ev => runPlayerGm(uid, ev.currentTarget, { action: "unstuck" }));
        $("#gm-max-currencies", host)?.addEventListener("click", () => {
          $("#gmv-lv", host).value = "70";
          $("#gmv-wlv", host).value = "6";
          $("#gmv-hcoin", host).value = "160000";
          $("#gmv-mcoin", host).value = "160000";
          $("#gmv-scoin", host).value = "50000000";
          $("#gmv-stam", host).value = "240";
        });
        $("#gm-values-form", host)?.addEventListener("submit", ev => {
          ev.preventDefault();
          runPlayerGm(uid, $("button[type=submit]", ev.currentTarget), {
            action: "set_values",
            level: Number($("#gmv-lv", host).value),
            world_level: Number($("#gmv-wlv", host).value),
            hcoin: Number($("#gmv-hcoin", host).value),
            mcoin: Number($("#gmv-mcoin", host).value),
            scoin: Number($("#gmv-scoin", host).value),
            stamina: Number($("#gmv-stam", host).value),
            stamina_reserve: Number($("#gmv-res", host).value)
          });
        });

        bindHandbookPicker(host, "#gm-av-id", "#gm-av-list", "Avatar", id => gmWorkshopState.unlockAvatarId = id);
        $("#gm-av-unlock", host)?.addEventListener("click", ev => {
          const avId = handbook.resolveId($("#gm-av-id", host).value);
          gmWorkshopState.unlockAvatarId = String(avId || "");
          gmWorkshopState.unlockAutoMax = $("#gm-av-automax", host).checked;
          runPlayerGm(uid, ev.currentTarget, { action: "unlock_avatar", avatar_id: avId, auto_max: gmWorkshopState.unlockAutoMax });
        });

        bindHandbookPicker(host, "#gm-rec-av", "#gm-rec-list", "Avatar", id => gmWorkshopState.recAvatarId = id);
        $("#gm-craft-6pc", host)?.addEventListener("click", ev => {
          const avId = handbook.resolveId($("#gm-rec-av", host).value);
          gmWorkshopState.recAvatarId = String(avId || "");
          runPlayerGm(uid, ev.currentTarget, { action: "build_avatar_relics", avatar_id: avId, auto_equip: true });
        });

        bindHandbookPicker(host, "#gm-item-id", "#gm-item-list", "Item", id => gmWorkshopState.grantItemId = id);
        $("#gm-item-grant", host)?.addEventListener("click", ev => {
          const itemId = handbook.resolveId($("#gm-item-id", host).value);
          gmWorkshopState.grantItemId = String(itemId || "");
          gmWorkshopState.grantCount = Number($("#gm-item-cnt", host).value) || 1;
          gmWorkshopState.grantLevel = Number($("#gm-item-lv", host).value) || 80;
          gmWorkshopState.grantRank = Number($("#gm-item-rk", host).value) || 5;
          runPlayerGm(uid, ev.currentTarget, {
            action: "grant_item",
            item_id: itemId,
            count: gmWorkshopState.grantCount,
            level: gmWorkshopState.grantLevel,
            rank: gmWorkshopState.grantRank
          });
        });

        bindHandbookPicker(host, "#gm-mission-id", "#gm-mission-list", "MainMission", id => gmWorkshopState.missionId = id);
        $("#gm-mission-start", host)?.addEventListener("click", ev => {
          const mid = handbook.resolveId($("#gm-mission-id", host).value);
          if (!mid) { toast("请先选择主线任务 ID", "bad"); return; }
          runPlayerGm(uid, ev.currentTarget, { action: "run_command", command: `/mission start ${mid}` });
        });
        $("#gm-mission-finish", host)?.addEventListener("click", ev => {
          const mid = handbook.resolveId($("#gm-mission-id", host).value);
          if (!mid) { toast("请先选择主线任务 ID", "bad"); return; }
          runPlayerGm(uid, ev.currentTarget, { action: "run_command", command: `/mission finishmain ${mid}` });
        });

        on(host, "[data-gm-quick]", "click", ev => runPlayerGm(uid, ev.currentTarget, JSON.parse(ev.currentTarget.dataset.gmQuick)));
        on(host, "[data-gm-cmd]", "click", ev => runPlayerGm(uid, ev.currentTarget, { action: "run_command", command: ev.currentTarget.dataset.gmCmd }));

        bindAdminRelicStudio($("#gm-relic-studio", host), uid);
      }

      function bindAdminRelicStudio(panel, uid) {
        if (!panel) return;
        const repaint = () => {
          panel.innerHTML = String(renderAdminRelicStudio());
          bindAdminRelicStudio(panel, uid);
        };

        bindHandbookPicker(panel, "#adm-rl-piece", "#adm-rl-list", "Relic", id => {
          gmWorkshopState.relicId = id;
          const mains = adminMainGroupForRelic(id);
          if (mains.length && !mains.some(m => m.id === Number(gmWorkshopState.relicMain))) {
            gmWorkshopState.relicMain = mains[0].id;
          }
          repaint();
        });
        $("#adm-rl-piece", panel)?.addEventListener("input", ev => gmWorkshopState.relicId = ev.currentTarget.value);
        $("#adm-rl-main", panel)?.addEventListener("change", ev => gmWorkshopState.relicMain = Number(ev.currentTarget.value));
        $("#adm-rl-lv", panel)?.addEventListener("input", ev => gmWorkshopState.relicLevel = clamp(Number(ev.currentTarget.value) || 0, 0, 15));
        $("#adm-rl-cnt", panel)?.addEventListener("input", ev => gmWorkshopState.relicCount = clamp(Number(ev.currentTarget.value) || 1, 1, 20));

        on(panel, "[data-adm-rl-preset]", "click", ev => {
          const p = ADMIN_RELIC_PRESETS[Number(ev.currentTarget.dataset.admRlPreset)];
          if (!p) return;
          const subs = adminSubGroupForRelic(handbook.resolveId(gmWorkshopState.relicId));
          const next = [];
          p.props.forEach((prop, idx) => {
            const hit = subs.find(s => s.prop === prop);
            if (hit) next.push({ id: hit.id, count: p.rolls[idx] || 2 });
          });
          if (next.length) { gmWorkshopState.relicSubs = next; repaint(); }
        });

        on(panel, "[data-adm-sub-inc]", "click", ev => {
          const id = Number(ev.currentTarget.dataset.admSubInc);
          const hit = gmWorkshopState.relicSubs.find(s => s.id === id);
          if (hit) hit.count = Math.min(6, hit.count + 1);
          else if (gmWorkshopState.relicSubs.length < 4) gmWorkshopState.relicSubs.push({ id, count: 1 });
          repaint();
        });
        on(panel, "[data-adm-sub-dec]", "click", ev => {
          const id = Number(ev.currentTarget.dataset.admSubDec);
          const idx = gmWorkshopState.relicSubs.findIndex(s => s.id === id);
          if (idx >= 0) {
            gmWorkshopState.relicSubs[idx].count--;
            if (gmWorkshopState.relicSubs[idx].count <= 0) gmWorkshopState.relicSubs.splice(idx, 1);
          }
          repaint();
        });

        $("#adm-rl-craft", panel)?.addEventListener("click", ev => {
          const relicId = handbook.resolveId(gmWorkshopState.relicId);
          const subsStr = gmWorkshopState.relicSubs.filter(s => s.id > 0 && s.count > 0).map(s => `${s.id}:${s.count}`).join(" ");
          runPlayerGm(uid, ev.currentTarget, {
            action: "craft_relic",
            item_id: relicId,
            main_affix: gmWorkshopState.relicMain,
            subs: subsStr,
            level: gmWorkshopState.relicLevel,
            count: gmWorkshopState.relicCount
          });
        });
      }

""";
    }
}
