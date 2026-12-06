namespace March7thHoney.WebServer.Pages;

public static partial class PlayerConsoleScripts
{
    private static string EmailView() => """
      // ===================================================== account & email
      registerView({
        id: "account",
        async load() {
          await loadProfile(true);
        },
        render(root) {
          renderAccountView(root);
        }
      });

      function renderAccountView(root) {
        const p = state.profile || {};
        const sec = p.security || {};
        const linked = Boolean(state.player?.email_linked || sec.email_linked);

        root.innerHTML = String(html`
          <div class="grid two">
            <section class="panel">
              <div class="panel-head">
                <h3>${t("acc.profile_title")}</h3>
                ${chip(`UID ${p.uid || state.player?.uid || ""}`, "subtle")}
              </div>
              <form id="acc-profile-form" class="panel-body stack">
                <label class="field">
                  <span>${t("ov.nickname")}</span>
                  <input id="acc-nickname" maxlength="24" value="${p.nickname || ""}" required>
                </label>
                <label class="field">
                  <span>${t("acc.signature")}</span>
                  <input id="acc-signature" maxlength="60" value="${p.signature || ""}" placeholder="${t("acc.sig_placeholder")}">
                </label>
                <div class="row">
                  <button class="btn primary small" type="submit">${t("acc.save_profile")}</button>
                </div>
              </form>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>${t("tab.email")}</h3>
                ${chip(linked ? t("acc.linked_badge") : t("acc.unlinked_badge"), linked ? "good" : "warn")}
              </div>
              <div class="panel-body stack">
                <p class="muted small">${t(linked ? "mail.linked" : "mail.hint")} ${sec.email_masked ? `(${sec.email_masked})` : ""}</p>
                ${linked ? "" : html`
                  <form class="stack" id="bind-mail">
                    <div class="input-row">
                      <label class="field grow">
                        <span>${t("mail.address")}</span>
                        <input type="email" name="email" maxlength="254" autocomplete="email" required>
                      </label>
                      <button type="button" class="btn ghost" id="mail-send" style="align-self:flex-end">${t("mail.send")}</button>
                    </div>
                    <div class="grid two">
                      <label class="field">
                        <span>${t("mail.code")}</span>
                        <input name="code" inputmode="numeric" autocomplete="one-time-code" pattern="[0-9]{8}" maxlength="8" required>
                      </label>
                      <label class="field">
                        <span>${t("login.password_label")}</span>
                        <input name="password" type="password" autocomplete="current-password" maxlength="1024" required>
                      </label>
                    </div>
                    <div class="row">
                      <button type="submit" class="btn primary small" disabled>${t("mail.confirm")}</button>
                    </div>
                    <p role="status" aria-live="polite" class="message"></p>
                  </form>`}
              </div>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>${t("acc.pwd_title")}</h3>
              </div>
              <form id="acc-pwd-form" class="panel-body stack" autocomplete="off">
                <label class="field">
                  <span>${t("acc.current_pwd")}</span>
                  <input id="acc-cur-pwd" type="password" autocomplete="current-password" maxlength="1024" required>
                </label>
                <div class="grid two">
                  <label class="field">
                    <span>${t("acc.new_pwd")}</span>
                    <input id="acc-new-pwd" type="password" autocomplete="new-password" maxlength="1024" required>
                  </label>
                  <label class="field">
                    <span>${t("acc.confirm_pwd")}</span>
                    <input id="acc-rep-pwd" type="password" autocomplete="new-password" maxlength="1024" required>
                  </label>
                </div>
                <div class="row">
                  <button class="btn primary small" type="submit">${t("acc.update_pwd")}</button>
                </div>
              </form>
            </section>

            <section class="panel">
              <div class="panel-head">
                <h3>${t("acc.security_title")}</h3>
                ${sec.batch_restricted ? chip(t("acc.batch_restricted"), "warn") : ""}
              </div>
              <div class="panel-body stack">
                <div class="kv-grid">
                  ${kv(t("acc.username"), p.username || state.player?.username || "-")}
                  ${kv(t("acc.role"), p.role || state.player?.role || "-")}
                  ${kv(t("acc.created_at"), fmtTime(sec.created_at))}
                  ${kv(t("acc.last_seen"), fmtTime(sec.last_seen_at))}
                  ${kv(t("acc.last_ip"), sec.last_ip || "-")}
                  ${kv(t("acc.devices"), String(sec.device_count ?? 0))}
                </div>
                ${(sec.known_devices || []).length ? html`
                  <div class="chip-list">
                    ${sec.known_devices.map(d => html`<span class="chip subtle mono">${d}</span>`)}
                  </div>` : ""}
                <div class="row">
                  <button class="btn ghost small" type="button" id="acc-revoke-other">${t("acc.revoke_sessions")}</button>
                </div>
              </div>
            </section>
          </div>`);

        $("#acc-profile-form", root)?.addEventListener("submit", async ev => {
          ev.preventDefault();
          const btn = $("button[type=submit]", ev.currentTarget);
          await run(btn, async () => {
            await api("/player/update-profile", {
              nickname: $("#acc-nickname", root).value.trim(),
              signature: $("#acc-signature", root).value.trim()
            });
            await loadProfile(true);
            renderAccountView(root);
          }, t("acc.profile_saved"));
        });

        $("#acc-pwd-form", root)?.addEventListener("submit", async ev => {
          ev.preventDefault();
          const cur = $("#acc-cur-pwd", root).value;
          const next = $("#acc-new-pwd", root).value;
          const rep = $("#acc-rep-pwd", root).value;
          if (next !== rep) {
            toast(t("acc.pwd_mismatch"), "bad");
            return;
          }
          const btn = $("button[type=submit]", ev.currentTarget);
          await run(btn, async () => {
            await api("/player/password", { current_password: cur, new_password: next });
            ev.currentTarget.reset();
            await refreshPlayer();
          }, t("acc.pwd_updated"));
        });

        $("#acc-revoke-other", root)?.addEventListener("click", async ev => {
          if (!await confirmDialog({ title: t("acc.revoke_sessions"), message: t("acc.revoke_confirm"), confirmLabel: t("common.confirm") })) return;
          await run(ev.currentTarget, async () => {
            const res = await api("/player/revoke-sessions", { kick_game: "false" });
            return res;
          }, r => r.output || t("common.done"));
        });

        if (linked) return;
        const form = $("#bind-mail", root), send = $("#mail-send", root), submit = $("button[type=submit]", form);
        const msg = $("[role=status]", form), email = form.elements.email;
        let challenge = "";
        email.addEventListener("input", () => { challenge = ""; submit.disabled = true; msg.textContent = ""; });
        send.onclick = async () => {
          if (!email.reportValidity()) return;
          const target = email.value.trim();
          send.disabled = true; submit.disabled = true; challenge = "";
          try {
            const res = await api("/player/email/code", { email: target });
            if (email.value.trim() !== target) return;
            challenge = res.data; submit.disabled = false; msg.textContent = t("mail.sent"); form.elements.code.focus();
          } catch (e) { msg.textContent = errorMessage(e); }
          finally { send.disabled = false; }
        };
        form.onsubmit = async event => {
          event.preventDefault();
          if (!challenge || submit.disabled) return;
          send.disabled = true; submit.disabled = true;
          try {
            await api("/player/email/bind", { email: email.value.trim(), challenge, code: form.elements.code.value, password: form.elements.password.value });
            form.reset();
            state.profile = null;
            await refreshPlayer();
            if (state.activeTab === "account") activateTab("account");
          } catch (e) { msg.textContent = errorMessage(e); }
          finally { send.disabled = false; submit.disabled = !challenge; }
        };
      }
""";
}
