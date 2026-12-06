namespace March7thHoney.WebServer.Pages;

public static partial class PlayerConsoleScripts
{
    private static string RescueView()
    {
        return """
      // ============================================================== rescue
      const rescueState = {
        cleanKind: "relic",
        cleanMaxLevel: 15,
        discardedOnly: false,
        entryId: "",
        fakeDate: ""
      };

      registerView({
        id: "rescue",
        async load() {
          await loadProfile(true);
          if (!rescueState.fakeDate && state.profile?.fake_time_date) {
            const rawDate = String(state.profile.fake_time_date);
            if (rawDate.length === 8) {
              rescueState.fakeDate = `${rawDate.slice(0, 4)}-${rawDate.slice(4, 6)}-${rawDate.slice(6, 8)}`;
            }
          }
        },
        render(root) {
          renderRescue(root);
        }
      });

      function renderRescue(root) {
        const online = Boolean(state.player?.online);
        const canClear = commandModel.allowed("clear") || commandModel.allowed("remove");
        const canMission = commandModel.allowed("mission");
        const canLineup = commandModel.allowed("lineup");
        const canScene = commandModel.allowed("scene");
        const canFakeTime = commandModel.allowed("faketime");
        const p = state.profile || {};

        root.innerHTML = String(html`
          <div class="grid two">
            <section class="panel">
              <div class="panel-head">
                <h3>${t("rs.unstuck_title")}</h3>
                ${chip(t("rs.works_offline"), "good")}
              </div>
              <div class="panel-body stack">
                <p class="muted small">${t("rs.unstuck_desc")}</p>
                <div class="kv-grid">
                  ${kv(t("ov.scene"), p.plane_id ? `${p.plane_id} / ${p.entry_id}` : "-")}
                  ${kv(t("ov.combat_state"), p.in_raid ? t("ov.in_raid") : p.in_battle ? t("ov.in_battle") : t("ov.exploring"))}
                </div>
                <div class="row">
                  <button class="btn primary" type="button" id="rs-unstuck">${t("rs.unstuck_btn")}</button>
                  ${canMission && online ? html`
                    <button class="btn ghost" type="button" id="rs-mission-repair">${t("rs.mission_repair")}</button>` : ""}
                </div>
              </div>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>${t("rs.clean_title")}</h3>
                ${canClear ? chip(t("rs.works_offline"), "good") : chip(t("common.locked"), "warn")}
              </div>
              <div class="panel-body stack">
                <p class="muted small">${t("rs.clean_desc")}</p>
                <div class="grid two">
                  <label class="field">
                    <span>${t("quick.giveall.kind")}</span>
                    <select id="rs-clean-kind">
                      ${option("relic", `${t("ov.relics")} (${p.relic_count ?? 0})`, rescueState.cleanKind)}
                      ${option("equipment", `${t("ov.equips")} (${p.equipment_count ?? 0})`, rescueState.cleanKind)}
                    </select>
                  </label>
                  <label class="field">
                    <span>${t("rs.clean_max_lv")}</span>
                    <input id="rs-clean-lv" type="number" min="0" max="80" value="${rescueState.cleanMaxLevel}">
                  </label>
                </div>
                <label class="remember">
                  <input id="rs-clean-discard" type="checkbox" ${rescueState.discardedOnly ? "checked" : ""}>
                  <span>${t("rs.clean_discard_only")}</span>
                </label>
                <div class="row">
                  <button class="btn ghost" type="button" id="rs-clean-run" ${canClear ? "" : "disabled"}>${t("rs.clean_btn")}</button>
                </div>
              </div>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>${t("rs.ingame_title")}</h3>
                ${online ? chip(t("shell.online"), "good") : chip(t("shell.offline"), "subtle")}
              </div>
              <div class="panel-body stack">
                <div class="row">
                  <button class="btn ghost small" type="button" id="rs-heal" ${canLineup && online ? "" : "disabled"}>${t("rs.heal_team")}</button>
                  <button class="btn ghost small" type="button" id="rs-mp" ${canLineup && online ? "" : "disabled"}>${t("rs.fill_mp")}</button>
                  <button class="btn ghost small" type="button" id="rs-scene-reload" ${canScene && online ? "" : "disabled"}>${t("rs.reload_scene")}</button>
                </div>
                <div class="grid two" style="border-top:1px solid var(--line);padding-top:10px">
                  <label class="field">
                    <span>${t("quick.scene.entry")}</span>
                    <div class="input-row">
                      <input id="rs-entry" type="number" value="${rescueState.entryId}" placeholder="2000101">
                      <button class="btn ghost small" type="button" id="rs-tp" ${canScene && online ? "" : "disabled"}>${t("quick.scene.title")}</button>
                    </div>
                  </label>
                  <label class="field">
                    <span>${t("quick.faketime.title")}</span>
                    <div class="input-row">
                      <input id="rs-date" type="date" value="${rescueState.fakeDate}">
                      <button class="btn ghost small" type="button" id="rs-date-set" ${canFakeTime && online ? "" : "disabled"}>${t("common.confirm")}</button>
                      <button class="btn ghost small" type="button" id="rs-date-off" ${canFakeTime && online ? "" : "disabled"}>${t("common.off")}</button>
                    </div>
                  </label>
                </div>
              </div>
            </section>

            <section class="panel danger-card">
              <div class="panel-head">
                <h3>${t("quick.reset.title")}</h3>
              </div>
              <div class="panel-body stack">
                <p class="muted small">${t("quick.reset.desc")}</p>
                <div class="row">
                  <button class="btn danger" type="button" id="rs-self-reset">${t("quick.reset.run")}</button>
                </div>
              </div>
            </section>
          </div>`);

        $("#rs-unstuck", root)?.addEventListener("click", async ev => {
          if (online && !await confirmDialog({ title: t("rs.unstuck_title"), message: t("rs.unstuck_online_confirm"), confirmLabel: t("rs.unstuck_btn") })) return;
          await run(ev.currentTarget, async () => {
            const res = await api("/player/unstuck", {});
            pushConsoleEntry("/player/unstuck", res.output || "OK", true);
            await loadProfile(true);
            renderRescue(root);
            return res;
          }, r => r.output || t("common.done"));
        });

        $("#rs-mission-repair", root)?.addEventListener("click", async ev => {
          const res = await execute("/mission repair", ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });

        $("#rs-clean-kind", root)?.addEventListener("change", ev => {
          rescueState.cleanKind = ev.currentTarget.value;
          rescueState.cleanMaxLevel = ev.currentTarget.value === "relic" ? 15 : 80;
          $("#rs-clean-lv", root).value = String(rescueState.cleanMaxLevel);
        });
        $("#rs-clean-lv", root)?.addEventListener("input", ev => { rescueState.cleanMaxLevel = Number(ev.currentTarget.value) || 0; });
        $("#rs-clean-discard", root)?.addEventListener("change", ev => { rescueState.discardedOnly = ev.currentTarget.checked; });

        $("#rs-clean-run", root)?.addEventListener("click", async ev => {
          if (!await confirmDialog({ title: t("rs.clean_title"), message: t("rs.clean_confirm"), danger: true, confirmLabel: t("rs.clean_btn") })) return;
          await run(ev.currentTarget, async () => {
            const res = await api("/player/clean-inventory", {
              kind: rescueState.cleanKind,
              max_level: String(rescueState.cleanMaxLevel),
              discarded_only: String(rescueState.discardedOnly)
            });
            pushConsoleEntry(`/player/clean-inventory ${rescueState.cleanKind}`, res.output || "OK", true);
            await loadProfile(true);
            renderRescue(root);
            return res;
          }, r => r.output || t("common.done"));
        });

        $("#rs-heal", root)?.addEventListener("click", async ev => {
          const res = await execute("/lineup heal", ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });
        $("#rs-mp", root)?.addEventListener("click", async ev => {
          const res = await execute("/lineup mp 5", ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });
        $("#rs-scene-reload", root)?.addEventListener("click", async ev => {
          const res = await execute("/scene reload", ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });
        $("#rs-entry", root)?.addEventListener("input", ev => { rescueState.entryId = ev.currentTarget.value; });
        $("#rs-tp", root)?.addEventListener("click", async ev => {
          const entry = String(rescueState.entryId || "").trim();
          if (!entry) { toast(t("console.empty"), "bad"); return; }
          const res = await execute(`/scene change ${entry}`, ev.currentTarget);
          if (res) toast(res.output || t("common.done"), "good");
        });
        $("#rs-date", root)?.addEventListener("input", ev => { rescueState.fakeDate = ev.currentTarget.value; });
        $("#rs-date-set", root)?.addEventListener("click", async ev => {
          if (!rescueState.fakeDate) { toast(t("console.empty"), "bad"); return; }
          const res = await execute(`/faketime ${rescueState.fakeDate}`, ev.currentTarget);
          if (res) {
            await loadProfile(true);
            toast(res.output || t("common.done"), "good");
          }
        });
        $("#rs-date-off", root)?.addEventListener("click", async ev => {
          const res = await execute("/faketime off", ev.currentTarget);
          if (res) {
            rescueState.fakeDate = "";
            await loadProfile(true);
            renderRescue(root);
            toast(res.output || t("common.done"), "good");
          }
        });

        $("#rs-self-reset", root)?.addEventListener("click", async ev => {
          const uid = state.player?.uid ?? "";
          if (!await confirmDialog({
            title: t("quick.reset.title"),
            message: t("quick.reset.confirm", { uid }),
            confirmLabel: t("quick.reset.run"),
            danger: true
          })) return;
          await run(ev.currentTarget, async () => {
            const payload = await api("/player/self-reset", { confirm: "true" });
            pushConsoleEntry("/player/self-reset", payload.output || t("quick.reset.done"), true);
            clearSession(false);
            return payload;
          }, t("quick.reset.done"));
        });
      }

""";
    }
}
