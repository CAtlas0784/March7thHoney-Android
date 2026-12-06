namespace March7thHoney.WebServer.Pages;

public static partial class PlayerConsoleScripts
{
    private static string QuickView()
    {
        return """
      // ============================================================ workshop
      const workshopState = {
        relicId: "",
        relicLevel: 15,
        relicCount: 1,
        mainAffix: 1,
        subs: [
          { id: 8, count: 2 },
          { id: 9, count: 3 },
          { id: 7, count: 2 },
          { id: 5, count: 1 }
        ],
        recommendAvatar: "",
        itemQuery: "",
        itemCount: 1,
        itemLevel: 80,
        itemRank: 5,
        unlockAvatar: "",
        autoMaxAvatar: true,
        bulkKind: "avatar",
        unlockKind: "mission"
      };

      const SUPPLY_PACKS = [
        { id: 1, count: 16000, key: "ws.pack.hcoin" },
        { id: 102, count: 100, key: "ws.pack.special_pass" },
        { id: 101, count: 100, key: "ws.pack.rail_pass" },
        { id: 2, count: 5000000, key: "ws.pack.scoin" },
        { id: 211, count: 300, key: "ws.pack.exp_book" },
        { id: 235, count: 2000, key: "ws.pack.relic_remains" },
        { id: 236, count: 20, key: "ws.pack.resin" },
        { id: 237, count: 30, key: "ws.pack.wishful_resin" }
      ];

      const SUB_PRESETS = [
        { key: "ws.preset.crit_atk", props: ["CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "AttackAddedRatio"], rolls: [2, 3, 2, 2] },
        { key: "ws.preset.crit_hp", props: ["CriticalChanceBase", "CriticalDamageBase", "SpeedDelta", "HPAddedRatio"], rolls: [2, 3, 2, 2] },
        { key: "ws.preset.break_spd", props: ["SpeedDelta", "BreakDamageAddedRatioBase", "AttackAddedRatio", "StatusResistanceBase"], rolls: [3, 4, 1, 1] },
        { key: "ws.preset.support_spd", props: ["SpeedDelta", "StatusResistanceBase", "HPAddedRatio", "DefenceAddedRatio"], rolls: [4, 2, 2, 1] }
      ];

      registerView({
        id: "workshop",
        async load() {
          await Promise.all([ensureGameData(), handbook.ensureDefault()]);
          if (!workshopState.relicId) {
            const firstPiece = state.gameData?.relics?.[0];
            if (firstPiece) {
              workshopState.relicId = String(firstPiece.relic_id);
              syncMainForRelic(firstPiece.relic_id);
            }
          }
        },
        render(root) {
          renderWorkshop(root);
        }
      });

      function inferRelicSlot(relicId) {
        const id = Number(relicId);
        const piece = (state.gameData?.relics || []).find(r => r.relic_id === id);
        if (piece) return piece.slot;
        // Standard HSR 5-star relic ID convention: 61xxx4..63xxx6 where last digit 1..6 is slot!
        if (id >= 30000 && id <= 69999) {
          const last = id % 10;
          if (last >= 1 && last <= 6) return last;
        }
        return 3;
      }

      function mainGroupForRelic(relicId) {
        const id = Number(relicId);
        const gd = state.gameData || {};
        const piece = (gd.relics || []).find(r => r.relic_id === id);
        if (piece && gd.main_groups?.[String(piece.main_group)]) {
          return gd.main_groups[String(piece.main_group)];
        }
        const slot = inferRelicSlot(id);
        return gd.main_groups?.[`5${slot}`] || Object.values(gd.main_groups || {})[0] || [];
      }

      function subGroupForRelic(relicId) {
        const id = Number(relicId);
        const gd = state.gameData || {};
        const piece = (gd.relics || []).find(r => r.relic_id === id);
        if (piece && gd.sub_groups?.[String(piece.sub_group)]) {
          return gd.sub_groups[String(piece.sub_group)];
        }
        return gd.sub_groups?.["5"] || Object.values(gd.sub_groups || {})[0] || [];
      }

      function syncMainForRelic(relicId) {
        const mains = mainGroupForRelic(relicId);
        if (mains.length && !mains.some(m => m.id === Number(workshopState.mainAffix))) {
          const preferred = mains.find(m => ["CriticalChanceBase", "SpeedDelta", "SPRatioBase"].includes(m.prop)) || mains[0];
          workshopState.mainAffix = preferred.id;
        }
      }

      function buildRelicCommandText() {
        const id = handbook.resolveId("Item", workshopState.relicId);
        if (!id || !/^\d+$/.test(id)) return "";
        const subs = workshopState.subs.filter(s => s.id > 0 && s.count > 0).slice(0, 4);
        const parts = [`/relic ${id}`, String(workshopState.mainAffix || 1)];
        for (const s of subs) parts.push(`${s.id}:${s.count}`);
        parts.push(`l${clamp(Number(workshopState.relicLevel) || 0, 0, 15)}`);
        const cnt = clamp(Number(workshopState.relicCount) || 1, 1, 20);
        if (cnt > 1) parts.push(`x${cnt}`);
        return parts.join(" ");
      }

      function renderWorkshop(root) {
        const online = Boolean(state.player?.online);
        const canRelic = commandModel.allowed("relic");
        const canGive = commandModel.allowed("give");
        const canAvatar = commandModel.allowed("avatar");
        const canGiveAll = commandModel.allowed("giveall");
        const canUnlock = commandModel.allowed("unlockall");
        const gd = state.gameData || {};

        root.innerHTML = String(html`
          ${online ? "" : html`<div class="notice">${t("ws.offline_note")}</div>`}

          <div class="split">
            <section class="panel" id="ws-relic-panel">
              ${renderRelicStudio()}
            </section>

            <div class="stack">
              <section class="panel">
                <div class="panel-head">
                  <h3>${t("ws.supply_title")}</h3>
                  ${canGive ? "" : chip(t("common.locked"), "warn")}
                </div>
                <div class="panel-body stack">
                  <div class="supply-grid">
                    ${SUPPLY_PACKS.map(pack => html`
                      <button type="button" class="supply-btn" data-supply-id="${pack.id}" data-supply-cnt="${pack.count}" ${canGive && online ? "" : "disabled"}>
                        <span>${t(pack.key)}</span>
                        <span class="mono muted">×${fmtNum(pack.count)}</span>
                      </button>`)}
                  </div>

                  <div style="border-top:1px solid var(--line);padding-top:12px" class="stack">
                    <div class="grid two">
                      <label class="field" style="grid-column:1/-1">
                        <span>${t("quick.give.item")}</span>
                        <div class="picker">
                          <input id="ws-item-input" type="text" autocomplete="off" spellcheck="false" value="${workshopState.itemQuery}" placeholder="${t("ws.item_placeholder")}">
                          <div id="ws-item-list" class="picker-list hidden"></div>
                        </div>
                      </label>
                      <label class="field">
                        <span>${t("quick.give.count")}</span>
                        <input id="ws-item-count" type="number" min="1" max="9999999" value="${workshopState.itemCount}">
                      </label>
                      <div class="input-row">
                        <label class="field">
                          <span>${t("quick.give.level")}</span>
                          <input id="ws-item-lv" type="number" min="1" max="80" value="${workshopState.itemLevel}">
                        </label>
                        <label class="field">
                          <span>${t("quick.give.rank")}</span>
                          <input id="ws-item-rk" type="number" min="1" max="5" value="${workshopState.itemRank}">
                        </label>
                      </div>
                    </div>
                    <div class="row">
                      <button class="btn primary small" type="button" id="ws-give-run" ${canGive && online ? "" : "disabled"}>${t("ws.grant_item")}</button>
                      <button class="btn ghost small" type="button" id="ws-give-console">${t("common.insert")}</button>
                    </div>
                  </div>
                </div>
              </section>

              <section class="panel">
                <div class="panel-head">
                  <h3>${t("ws.progression_title")}</h3>
                </div>
                <div class="panel-body stack">
                  <div class="stack">
                    <label class="field">
                      <span>${t("ws.unlock_avatar")}</span>
                      <div class="input-row">
                        <div class="picker grow">
                          <input id="ws-av-input" type="text" autocomplete="off" spellcheck="false" value="${workshopState.unlockAvatar}" placeholder="${t("ws.avatar_placeholder")}">
                          <div id="ws-av-list" class="picker-list hidden"></div>
                        </div>
                        <button class="btn primary small" type="button" id="ws-av-run" ${canAvatar && online ? "" : "disabled"}>${t("handbook.to_avatar")}</button>
                      </div>
                    </label>
                    <label class="remember">
                      <input id="ws-av-automax" type="checkbox" ${workshopState.autoMaxAvatar ? "checked" : ""}>
                      <span>${t("ws.avatar_automax")}</span>
                    </label>
                  </div>

                  <div class="grid two" style="border-top:1px solid var(--line);padding-top:12px">
                    <div class="field">
                      <span>${t("quick.giveall.title")}</span>
                      <div class="input-row">
                        <select id="ws-bulk-kind">
                          ${["avatar", "equipment", "material", "relic", "pet", "skin", "path"].map(k => option(k, k, workshopState.bulkKind))}
                        </select>
                        <button class="btn ghost small" type="button" id="ws-bulk-run" ${canGiveAll && online ? "" : "disabled"}>${t("common.run")}</button>
                      </div>
                    </div>
                    <div class="field">
                      <span>${t("quick.unlock.title")}</span>
                      <div class="input-row">
                        <select id="ws-unlock-kind">
                          ${["mission", "quest", "tutorial", "rogue", "challenge", "grid"].map(k => option(k, k, workshopState.unlockKind))}
                        </select>
                        <button class="btn ghost small" type="button" id="ws-unlock-run" ${canUnlock && online ? "" : "disabled"}>${t("common.run")}</button>
                      </div>
                    </div>
                  </div>
                </div>
              </section>
            </div>
          </div>`);

        bindRelicStudio($("#ws-relic-panel", root));
        bindSupplyAndProgression(root);
      }

      function renderRelicStudio() {
        const canRelic = commandModel.allowed("relic");
        const online = Boolean(state.player?.online);
        const gd = state.gameData || {};
        const canCraftNow = canRelic && (online || gd.has_resource_tables);
        const resolvedId = handbook.resolveId("Item", workshopState.relicId);
        const slot = inferRelicSlot(resolvedId);
        const mains = mainGroupForRelic(resolvedId);
        const subs = subGroupForRelic(resolvedId);
        const selectedMap = new Map(workshopState.subs.map(s => [Number(s.id), Number(s.count)]));
        const totalRolls = workshopState.subs.reduce((sum, s) => sum + (Number(s.count) || 0), 0);
        const pieceName = handbook.name("Item", resolvedId) ||
          (gd.relics || []).find(r => String(r.relic_id) === String(resolvedId))?.name || "";

        return html`
          <div class="panel-head">
            <div>
              <h3>${t("ws.relic_title")}</h3>
            </div>
            <div class="row">
              ${chip(t(`ws.slot.${slot}`), "accent")}
              ${canRelic ? "" : chip(t("common.locked"), "warn")}
            </div>
          </div>
          <div class="panel-body stack">
            ${(gd.recommendations || []).length ? html`
              <label class="field">
                <span>${t("ws.rec_avatar")}</span>
                <div class="input-row">
                  <div class="picker grow">
                    <input id="rl-rec-av" type="text" autocomplete="off" spellcheck="false" value="${workshopState.recommendAvatar}" placeholder="${t("ws.rec_placeholder")}">
                    <div id="rl-rec-list" class="picker-list hidden"></div>
                  </div>
                  <button class="btn ghost small" type="button" id="rl-craft-set6" ${canCraftNow ? "" : "disabled"}>${t("ws.craft_set6")}</button>
                </div>
              </label>` : ""}

            <div class="grid two">
              <label class="field" style="grid-column:1/-1">
                <span>${t("ws.relic_piece")} ${pieceName ? html`<strong class="muted">· ${pieceName}</strong>` : ""}</span>
                <div class="picker">
                  <input id="rl-piece" type="text" autocomplete="off" spellcheck="false" value="${workshopState.relicId}" placeholder="${t("ws.relic_placeholder")}">
                  <div id="rl-piece-list" class="picker-list hidden"></div>
                </div>
              </label>

              <label class="field">
                <span>${t("ws.main_stat")}</span>
                <select id="rl-main">
                  ${mains.map(m => option(m.id, `${propLabel(m.prop)} (#${m.id})`, workshopState.mainAffix))}
                </select>
              </label>

              <div class="input-row">
                <label class="field">
                  <span>${t("quick.give.level")}</span>
                  <input id="rl-level" type="number" min="0" max="15" value="${workshopState.relicLevel}">
                </label>
                <label class="field">
                  <span>${t("quick.give.count")}</span>
                  <input id="rl-count" type="number" min="1" max="20" value="${workshopState.relicCount}">
                </label>
              </div>
            </div>

            <div class="stack" style="gap:8px">
              <div class="row space-between">
                <span class="small muted">${t("ws.sub_stats", { selected: workshopState.subs.length, rolls: totalRolls })}</span>
                <div class="chip-list">
                  ${SUB_PRESETS.map((p, idx) => html`
                    <button type="button" class="chip clickable" data-sub-preset="${idx}">${t(p.key)}</button>`)}
                </div>
              </div>

              <div class="sub-grid">
                ${subs.map(s => {
                  const rolls = selectedMap.get(s.id) || 0;
                  return html`
                    <div class="sub-row ${rolls > 0 ? "selected" : ""}">
                      <span>${propLabel(s.prop)}</span>
                      <div class="stepper">
                        <button type="button" data-sub-dec="${s.id}" ${rolls <= 0 ? "disabled" : ""}>-</button>
                        <span>${rolls}</span>
                        <button type="button" data-sub-inc="${s.id}" ${(rolls === 0 && workshopState.subs.length >= 4) || rolls >= 6 ? "disabled" : ""}>+</button>
                      </div>
                    </div>`;
                })}
              </div>
            </div>

            <div class="quick-preview">
              <code id="rl-preview">${buildRelicCommandText() || "—"}</code>
              <button class="btn ghost small" type="button" id="rl-copy">${t("common.copy")}</button>
            </div>

            <div class="row">
              <button class="btn primary" type="button" id="rl-craft" ${canCraftNow ? "" : "disabled"}>${t("ws.craft_btn")}</button>
              <button class="btn ghost" type="button" id="rl-to-console">${t("common.insert")}</button>
            </div>
          </div>`;
      }

      function bindRelicStudio(panel) {
        if (!panel) return;
        const repaint = () => {
          panel.innerHTML = String(renderRelicStudio());
          bindRelicStudio(panel);
        };

        // Relic piece picker: combines GameData relic table if loaded, otherwise Handbook Item 61000..69999
        const pieceInput = $("#rl-piece", panel);
        const pieceList = $("#rl-piece-list", panel);
        if (pieceInput && pieceList) {
          const searchPieces = query => {
            const q = String(query || "").trim().toLowerCase();
            const gdRelics = state.gameData?.relics || [];
            if (gdRelics.length) {
              return gdRelics
                .map(r => ({ id: r.relic_id, text: r.name || handbook.name("Item", r.relic_id) || `Set ${r.set_id} · ${t(`ws.slot.${r.slot}`)}` }))
                .filter(e => !q || String(e.id).startsWith(q) || e.text.toLowerCase().includes(q))
                .slice(0, 30);
            }
            return handbook.search("Item", q, 30, entry => entry.id >= 61000 && entry.id <= 69999);
          };

          const paintPieces = () => {
            const matches = searchPieces(pieceInput.value);
            if (!matches.length) { pieceList.classList.add("hidden"); return; }
            pieceList.classList.remove("hidden");
            pieceList.innerHTML = String(html`${matches.map(e => html`
              <button type="button" class="picker-item" data-pick="${e.id}">
                <span class="id">${e.id}</span><span class="name">${e.text}</span>
              </button>`)}`);
            on(pieceList, "[data-pick]", "mousedown", ev => {
              ev.preventDefault();
              workshopState.relicId = ev.currentTarget.dataset.pick;
              syncMainForRelic(workshopState.relicId);
              pieceList.classList.add("hidden");
              repaint();
            });
          };

          pieceInput.addEventListener("focus", paintPieces);
          pieceInput.addEventListener("input", () => {
            workshopState.relicId = pieceInput.value;
            paintPieces();
            const preview = $("#rl-preview", panel);
            if (preview) preview.textContent = buildRelicCommandText() || "—";
          });
          pieceInput.addEventListener("change", () => {
            syncMainForRelic(handbook.resolveId("Item", pieceInput.value));
            repaint();
          });
          pieceInput.addEventListener("blur", () => setTimeout(() => pieceList.classList.add("hidden"), 140));
        }

        bindInputPicker(panel, "#rl-rec-av", "#rl-rec-list", "Avatar", null, pickedId => {
          workshopState.recommendAvatar = pickedId;
          applyRecommendedPreview(Number(pickedId));
          repaint();
        });

        $("#rl-main", panel)?.addEventListener("change", ev => {
          workshopState.mainAffix = Number(ev.currentTarget.value);
          const preview = $("#rl-preview", panel);
          if (preview) preview.textContent = buildRelicCommandText() || "—";
        });
        $("#rl-level", panel)?.addEventListener("input", ev => {
          workshopState.relicLevel = clamp(Number(ev.currentTarget.value) || 0, 0, 15);
          const preview = $("#rl-preview", panel);
          if (preview) preview.textContent = buildRelicCommandText() || "—";
        });
        $("#rl-count", panel)?.addEventListener("input", ev => {
          workshopState.relicCount = clamp(Number(ev.currentTarget.value) || 1, 1, 20);
          const preview = $("#rl-preview", panel);
          if (preview) preview.textContent = buildRelicCommandText() || "—";
        });

        on(panel, "[data-sub-preset]", "click", ev => {
          const preset = SUB_PRESETS[Number(ev.currentTarget.dataset.subPreset)];
          if (!preset) return;
          const subs = subGroupForRelic(handbook.resolveId("Item", workshopState.relicId));
          const next = [];
          preset.props.forEach((prop, idx) => {
            const found = subs.find(s => s.prop === prop);
            if (found) next.push({ id: found.id, count: preset.rolls[idx] || 2 });
          });
          workshopState.subs = next;
          repaint();
        });

        on(panel, "[data-sub-inc]", "click", ev => {
          const id = Number(ev.currentTarget.dataset.subInc);
          const existing = workshopState.subs.find(s => s.id === id);
          if (existing) existing.count = Math.min(6, existing.count + 1);
          else if (workshopState.subs.length < 4) workshopState.subs.push({ id, count: 1 });
          repaint();
        });

        on(panel, "[data-sub-dec]", "click", ev => {
          const id = Number(ev.currentTarget.dataset.subDec);
          const idx = workshopState.subs.findIndex(s => s.id === id);
          if (idx >= 0) {
            workshopState.subs[idx].count--;
            if (workshopState.subs[idx].count <= 0) workshopState.subs.splice(idx, 1);
          }
          repaint();
        });

        $("#rl-copy", panel)?.addEventListener("click", () => {
          const cmd = buildRelicCommandText();
          if (cmd) copyText(cmd);
        });
        $("#rl-to-console", panel)?.addEventListener("click", () => {
          const cmd = buildRelicCommandText();
          if (!cmd) { toast(t("ws.pick_relic_first"), "bad"); return; }
          sendToConsole(cmd);
        });

        $("#rl-craft", panel)?.addEventListener("click", async ev => {
          const id = handbook.resolveId("Item", workshopState.relicId);
          if (!id || !/^\d+$/.test(id)) { toast(t("ws.pick_relic_first"), "bad"); return; }
          const subs = workshopState.subs.filter(s => s.id > 0 && s.count > 0).map(s => `${s.id}:${s.count}`).join(" ");
          await run(ev.currentTarget, async () => {
            const res = await api("/player/craft-relic", {
              relic_id: id,
              level: String(workshopState.relicLevel),
              count: String(workshopState.relicCount),
              main_affix: String(workshopState.mainAffix),
              subs
            });
            pushConsoleEntry(buildRelicCommandText(), res.output || "OK", true);
            state.profile = null;
            return res;
          }, r => r.output || t("ws.crafted"));
        });

        $("#rl-craft-set6", panel)?.addEventListener("click", async ev => {
          const avId = Number(handbook.resolveId("Avatar", $("#rl-rec-av", panel)?.value || workshopState.recommendAvatar));
          const rec = (state.gameData?.recommendations || []).find(r => r.avatar_id === avId);
          if (!rec) { toast(t("ws.no_rec_for_avatar"), "bad"); return; }
          await run(ev.currentTarget, async () => {
            let crafted = 0;
            for (let slot = 1; slot <= 6; slot++) {
              const targetSet = slot <= 4 ? rec.set4_id : rec.set2_id;
              const piece = (state.gameData?.relics || []).find(p => p.set_id === targetSet && p.slot === slot);
              if (!piece) continue;
              const mains = mainGroupForRelic(piece.relic_id);
              const wantProp = rec.slot_props?.[String(slot)];
              const mainObj = mains.find(m => m.prop === wantProp) || mains[0];
              const subPool = subGroupForRelic(piece.relic_id);
              const chosenSubs = (rec.sub_props || [])
                .filter(sp => sp !== mainObj?.prop)
                .map(sp => subPool.find(s => s.prop === sp))
                .filter(Boolean)
                .slice(0, 4)
                .map((s, idx) => `${s.id}:${idx < 2 ? 3 : 2}`)
                .join(" ");
              await api("/player/craft-relic", {
                relic_id: String(piece.relic_id),
                level: "15",
                count: "1",
                main_affix: String(mainObj?.id || 1),
                subs: chosenSubs
              });
              crafted++;
            }
            state.profile = null;
            return crafted;
          }, cnt => t("ws.crafted_set", { count: cnt }));
        });
      }

      function applyRecommendedPreview(avatarId) {
        const rec = (state.gameData?.recommendations || []).find(r => r.avatar_id === avatarId);
        if (!rec) return;
        const bodyPiece = (state.gameData?.relics || []).find(p => p.set_id === rec.set4_id && p.slot === 3)
          || (state.gameData?.relics || []).find(p => p.set_id === rec.set4_id);
        if (!bodyPiece) return;
        workshopState.relicId = String(bodyPiece.relic_id);
        const mains = mainGroupForRelic(bodyPiece.relic_id);
        const wantMain = rec.slot_props?.[String(bodyPiece.slot)];
        workshopState.mainAffix = (mains.find(m => m.prop === wantMain) || mains[0])?.id || 1;
        const subPool = subGroupForRelic(bodyPiece.relic_id);
        const subs = (rec.sub_props || [])
          .map(sp => subPool.find(s => s.prop === sp))
          .filter(Boolean)
          .slice(0, 4)
          .map((s, idx) => ({ id: s.id, count: idx < 2 ? 3 : 2 }));
        if (subs.length) workshopState.subs = subs;
      }

      function bindSupplyAndProgression(root) {
        on(root, "[data-supply-id]", "click", async ev => {
          const id = ev.currentTarget.dataset.supplyId;
          const cnt = ev.currentTarget.dataset.supplyCnt;
          const res = await execute(`/give ${id} x${cnt}`, ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });

        bindInputPicker(root, "#ws-item-input", "#ws-item-list", "Item", null, picked => {
          workshopState.itemQuery = picked;
        });
        $("#ws-item-input", root)?.addEventListener("input", ev => { workshopState.itemQuery = ev.currentTarget.value; });
        $("#ws-item-count", root)?.addEventListener("input", ev => { workshopState.itemCount = ev.currentTarget.value; });
        $("#ws-item-lv", root)?.addEventListener("input", ev => { workshopState.itemLevel = ev.currentTarget.value; });
        $("#ws-item-rk", root)?.addEventListener("input", ev => { workshopState.itemRank = ev.currentTarget.value; });

        const buildGiveCmd = () => {
          const id = handbook.resolveId("Item", workshopState.itemQuery);
          if (!id) return "";
          const cnt = Number(workshopState.itemCount) || 1;
          const lv = Number(workshopState.itemLevel) || 1;
          const rk = Number(workshopState.itemRank) || 1;
          return `/give ${id}${cnt > 1 ? ` x${cnt}` : ""}${lv > 1 ? ` l${lv}` : ""}${rk > 1 ? ` r${rk}` : ""}`;
        };

        $("#ws-give-run", root)?.addEventListener("click", async ev => {
          const cmd = buildGiveCmd();
          if (!cmd) { toast(t("console.empty"), "bad"); return; }
          const res = await execute(cmd, ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });
        $("#ws-give-console", root)?.addEventListener("click", () => {
          const cmd = buildGiveCmd();
          if (!cmd) { toast(t("console.empty"), "bad"); return; }
          sendToConsole(cmd);
        });

        bindInputPicker(root, "#ws-av-input", "#ws-av-list", "Avatar", null, picked => {
          workshopState.unlockAvatar = picked;
        });
        $("#ws-av-input", root)?.addEventListener("input", ev => { workshopState.unlockAvatar = ev.currentTarget.value; });
        $("#ws-av-automax", root)?.addEventListener("change", ev => { workshopState.autoMaxAvatar = ev.currentTarget.checked; });

        $("#ws-av-run", root)?.addEventListener("click", async ev => {
          const id = handbook.resolveId("Avatar", workshopState.unlockAvatar);
          if (!id) { toast(t("console.empty"), "bad"); return; }
          const res = await execute(`/avatar get ${id}`, ev.currentTarget);
          if (res && workshopState.autoMaxAvatar) {
            await api("/player/upgrade-avatar", { avatar_id: id, mode: "max" });
            toast(t("ov.upgraded"), "good");
          } else if (res) {
            toast(res.output || t("common.done"), "good");
          }
        });

        $("#ws-bulk-kind", root)?.addEventListener("change", ev => { workshopState.bulkKind = ev.currentTarget.value; });
        $("#ws-bulk-run", root)?.addEventListener("click", async ev => {
          const kind = workshopState.bulkKind;
          const suffix = kind === "avatar" ? " l80 r6" : kind === "equipment" ? " l80 r5" : "";
          const res = await execute(`/giveall ${kind}${suffix}`, ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });

        $("#ws-unlock-kind", root)?.addEventListener("change", ev => { workshopState.unlockKind = ev.currentTarget.value; });
        $("#ws-unlock-run", root)?.addEventListener("click", async ev => {
          const res = await execute(`/unlockall ${workshopState.unlockKind}`, ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });
      }

""";
    }
}
