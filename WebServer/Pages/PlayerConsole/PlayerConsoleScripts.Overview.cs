namespace March7thHoney.WebServer.Pages;

public static partial class PlayerConsoleScripts
{
    private static string OverviewView()
    {
        return """
      // ============================================================ overview
      const overviewState = { query: "" };

      registerView({
        id: "overview",
        async load() {
          await Promise.all([loadProfile(true), handbook.ensureDefault()]);
        },
        render(root) {
          renderOverview(root);
        }
      });

      function resolveAvatarLabel(avatar) {
        const hbName = handbook.name("Avatar", avatar.path_id) || handbook.name("Avatar", avatar.id);
        return avatar.name || hbName || `#${avatar.id}`;
      }

      function resolveItemLabel(itemId, fallback) {
        if (!itemId) return "";
        return fallback || handbook.name("Item", itemId) || `#${itemId}`;
      }

      function renderOverview(root) {
        const p = state.profile || {};
        const avatars = p.avatars || [];
        const mails = p.mails || [];
        const canAvatar = commandModel.allowed("avatar");
        const canLevel = commandModel.allowed("setlevel");

        root.innerHTML = String(html`
          <div class="metric-grid">
            ${metric(t("ov.trailblaze"), `Lv.${p.level ?? 1}`, t("ov.world_level", { wl: p.world_level ?? 0 }))}
            ${metric(t("ov.hcoin"), fmtNum(p.hcoin), p.mcoin ? `${t("ov.mcoin")} ${fmtNum(p.mcoin)}` : "")}
            ${metric(t("ov.scoin"), fmtNum(p.scoin))}
            ${metric(t("ov.stamina"), `${p.stamina ?? 0} / 300`, `${t("ov.reserve")} ${p.stamina_reserve ?? 0}`)}
            ${metric(t("ov.avatars"), fmtNum(avatars.length), `${t("ov.lineup_count", { count: (p.lineup || []).length })}`)}
            ${metric(t("ov.bag"), `${fmtNum(p.relic_count)} ${t("ov.relics")}`, `${fmtNum(p.equipment_count)} ${t("ov.equips")} · ${fmtNum(p.material_count)} ${t("ov.mats")}`)}
          </div>

          <section class="panel">
            <div class="toolbar">
              <h3>${t("ov.roster_title")} (${avatars.length})</h3>
              <input id="ov-avatar-search" type="search" placeholder="${t("ov.search_avatar")}" value="${overviewState.query}">
              ${canLevel && p.online ? html`
                <button class="btn ghost small" type="button" id="ov-max-tl">${t("ov.set_tl70")}</button>` : ""}
              ${canAvatar && p.online && avatars.length ? html`
                <button class="btn ghost small" type="button" id="ov-max-all">${t("ov.max_all")}</button>` : ""}
            </div>
            <div id="ov-avatar-list"></div>
          </section>

          <div class="grid two">
            <section class="panel">
              <div class="panel-head">
                <h3>${t("ov.save_status")}</h3>
                ${chip(p.online ? t("shell.online") : t("shell.offline"), p.online ? "good" : "subtle")}
              </div>
              <div class="panel-body kv-grid">
                ${kv(t("ov.nickname"), p.nickname || "-")}
                ${kv("UID", p.uid)}
                ${kv(t("ov.scene"), p.plane_id ? `${p.plane_id} / ${p.entry_id}` : "-")}
                ${kv(t("ov.missions"), `${p.finished_missions ?? 0} ${t("ov.done")} · ${p.running_missions ?? 0} ${t("ov.active")}`)}
                ${kv(t("ov.faketime"), p.fake_time_date ? String(p.fake_time_date) : t("common.off"))}
                ${kv(t("ov.combat_state"), p.in_battle ? t("ov.in_battle") : p.in_raid ? t("ov.in_raid") : t("ov.exploring"))}
              </div>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>${t("ov.mailbox")} (${mails.length})</h3>
              </div>
              ${mails.length ? html`
                <div class="table-wrap" style="max-height:220px" tabindex="0">
                  <table>
                    <thead><tr><th>${t("ov.mail_title")}</th><th>${t("ov.mail_sender")}</th><th class="w-actions">${t("ov.mail_attach")}</th></tr></thead>
                    <tbody>
                      ${mails.map(m => html`
                        <tr>
                          <td><strong>${m.title || "-"}</strong></td>
                          <td class="muted">${m.sender || "-"}</td>
                          <td class="w-actions mono">${m.attachment_count ? `×${m.attachment_count}` : "-"}</td>
                        </tr>`)}
                    </tbody>
                  </table>
                </div>` : emptyState(t("ov.no_mail"))}
            </section>
          </div>`);

        paintAvatarTable(root);

        $("#ov-avatar-search", root)?.addEventListener("input", event => {
          overviewState.query = event.currentTarget.value;
          paintAvatarTable(root);
        });
        $("#ov-max-tl", root)?.addEventListener("click", async event => {
          const res = await execute("/setlevel 70", event.currentTarget);
          if (res) {
            await loadProfile(true);
            renderOverview(root);
          }
        });
        $("#ov-max-all", root)?.addEventListener("click", async event => {
          if (!await confirmDialog({ title: t("ov.max_all"), message: t("ov.max_all_confirm"), confirmLabel: t("ov.max_all") })) return;
          await run(event.currentTarget, async () => {
            await api("/player/exec", { command: "/avatar level -1 80" });
            await api("/player/exec", { command: "/avatar rank -1 6" });
            await api("/player/exec", { command: "/avatar talent -1 10" });
            await loadProfile(true);
            renderOverview(root);
          }, t("ov.upgraded"));
        });
      }

      function paintAvatarTable(root) {
        const host = $("#ov-avatar-list", root);
        if (!host) return;
        const avatars = state.profile?.avatars || [];
        const canAvatar = commandModel.allowed("avatar");
        const q = overviewState.query.trim().toLowerCase();
        const filtered = q
          ? avatars.filter(a => String(a.id).includes(q) || String(a.path_id).includes(q) || resolveAvatarLabel(a).toLowerCase().includes(q))
          : avatars;

        if (!filtered.length) {
          host.innerHTML = String(emptyState(avatars.length ? t("common.no_results") : t("ov.no_avatars")));
          return;
        }

        host.innerHTML = String(html`
          <div class="table-wrap" tabindex="0">
            <table>
              <thead>
                <tr>
                  <th>${t("handbook.section.Avatar")}</th>
                  <th>${t("quick.give.level")}</th>
                  <th>${t("quick.avatar.rank")}</th>
                  <th>${t("ov.lightcone")}</th>
                  <th>${t("ov.relic_equipped")}</th>
                  ${canAvatar ? html`<th class="w-actions"></th>` : ""}
                </tr>
              </thead>
              <tbody>
                ${filtered.map(a => html`
                  <tr>
                    <td>
                      <strong>${resolveAvatarLabel(a)}</strong>
                      <span class="muted mono small" style="margin-left:5px">#${a.path_id}</span>
                      ${a.in_lineup ? chip(t("ov.in_team"), "accent") : ""}
                    </td>
                    <td class="mono">Lv.${a.level} <span class="muted">A${a.promotion}</span></td>
                    <td class="mono">E${a.rank}</td>
                    <td>
                      ${a.equip_id
                        ? html`<span>${resolveItemLabel(a.equip_id, a.equip_name)}</span> <span class="muted mono small">Lv.${a.equip_level} S${a.equip_rank}</span>`
                        : html`<span class="muted">-</span>`}
                    </td>
                    <td class="mono">${a.relic_count} / 6</td>
                    ${canAvatar ? html`
                      <td class="w-actions">
                        <div class="row-actions">
                          ${a.level < 80 ? html`<button class="btn ghost small" type="button" data-up-av="${a.path_id}" data-up-mode="level">Lv.80</button>` : ""}
                          ${a.rank < 6 ? html`<button class="btn ghost small" type="button" data-up-av="${a.path_id}" data-up-mode="rank">E6</button>` : ""}
                          <button class="btn primary small" type="button" data-up-av="${a.path_id}" data-up-mode="max">${t("ov.max_one")}</button>
                        </div>
                      </td>` : ""}
                  </tr>`)}
              </tbody>
            </table>
          </div>`);

        on(host, "[data-up-av]", "click", async event => {
          const avatarId = Number(event.currentTarget.dataset.upAv);
          const mode = event.currentTarget.dataset.upMode;
          await run(event.currentTarget, async () => {
            const res = await api("/player/upgrade-avatar", { avatar_id: String(avatarId), mode });
            pushConsoleEntry(`/player/upgrade-avatar ${avatarId} ${mode}`, res.output || "OK", true);
            await loadProfile(true);
            paintAvatarTable(root);
          }, t("ov.upgraded"));
        });
      }

""";
    }
}
