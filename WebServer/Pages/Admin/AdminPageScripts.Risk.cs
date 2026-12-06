namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string RiskModule()
    {
        return """
      // ================================================================ risk
      const riskState = {
        view: "cases",
        data: null,
        casesData: null,
        rulesData: null,
        allowData: null,
        eventsData: null,
        caseFilter: { status: "open", severity: "", rule: "" },
        eventFilter: { uid: "", ip: "", device: "", source: "", result: "" },
        selectedCase: null,
        caseGraph: null,
        group: null,
        error: "",
        selectedUid: null,
        detail: null,
        showPolicy: false
      };

      const RISK_TABS = ["cases", "rules", "allowlist", "engine", "groups", "events", "audits"];
      const TARGET_LABELS = { account: "账号", device: "设备指纹", ip: "IP 地址", cidr: "CIDR 网段" };

      registerModule({
        id: "risk",
        icon: '<svg viewBox="0 0 20 20"><path d="M10 2.5 16.5 5v4.8c0 4.2-2.7 6.8-6.5 8.2-3.8-1.4-6.5-4-6.5-8.2V5z"/><path d="M10 6.8v3.8M10 13.4h.01"/></svg>',
        async load({ params }) {
          const token = state.renderToken;
          const view = RISK_TABS.includes(params.view) ? params.view :
            params.group ? "group" : params.id ? "account" : "cases";
          Object.assign(riskState, { view, data: null, group: null, detail: null, selectedUid: null, error: "" });

          if (view === "cases") {
            const data = await api("/admin/api/risk/cases", { query: riskState.caseFilter });
            if (state.renderToken === token) {
              riskState.casesData = data;
              if (state.cache.overview?.stats) state.cache.overview.stats.open_risk_cases = data.open_count || 0;
              renderNav();
            }
          } else if (view === "rules") {
            blocksState.draft = params.kind ? params : {};
            await loadIdentityBlocks();
          } else if (view === "allowlist") {
            const data = await api("/admin/api/risk/allowlist");
            if (state.renderToken === token) riskState.allowData = data;
          } else if (view === "engine") {
            const data = await api("/admin/api/risk/rules");
            if (state.renderToken === token) riskState.rulesData = data;
          } else if (view === "events") {
            const data = await api("/admin/api/risk/events", { query: riskState.eventFilter });
            if (state.renderToken === token) riskState.eventsData = data;
          } else if (view === "groups" || view === "audits") {
            const data = await api(`/admin/api/risk/${view}`);
            if (state.renderToken === token) riskState.data = data;
          } else {
            if (view === "group") {
              try {
                const group = await api("/admin/api/risk/groups/detail", { query: { key: params.group } });
                if (state.renderToken !== token) return;
                riskState.group = group;
              } catch (error) {
                if (state.renderToken === token) riskState.error = error.status === 404 ? t("risk.groups.gone") : errorMessage(error);
                return;
              }
            }
            const uid = Number(params.id);
            if (uid && (view === "account" || riskState.group?.nodes?.some(n => n.uid === uid))) {
              riskState.selectedUid = uid;
              try {
                const data = await api(`/admin/api/risk/accounts/${uid}?peers=true`);
                if (state.renderToken === token) riskState.detail = { data };
              } catch (error) {
                if (state.renderToken === token) riskState.detail = { error: errorMessage(error) };
              }
            }
          }
        },
        render: renderRisk
      });

      function scorePill(score, level) {
        const cls = level || (score >= 85 ? "critical" : score >= 65 ? "high" : score >= 35 ? "medium" : "low");
        const text = level === "whitelisted" ? t("risk.level.whitelisted") : String(score ?? 0);
        return html`<span class="score-pill ${cls}">${text}</span>`;
      }

      function renderRisk(root) {
        const view = riskState.view;
        setModuleActions("");
        if (view === "group" || view === "account") {
          root.innerHTML = String(html`<div class="actions"><a class="btn ghost small" href="#/risk">‹ 返回风控中心</a></div>
            <div id="risk-body"></div>`);
          const body = $("#risk-body", root);
          if (view === "group") renderRiskGraph(body);
          else {
            body.innerHTML = String(html`<section class="panel" id="risk-detail-host"></section>`);
            renderRiskDetailPanel();
          }
          return;
        }

        setModuleActions(html`
          <form id="risk-quick-graph" class="row">
            <select id="rq-type" class="inline-select">
              ${option("account", "查账号", "account")}
              ${option("ip", "查 IP", "account")}
              ${option("device", "查设备", "account")}
            </select>
            <input id="rq-val" style="width:150px" placeholder="UID / 用户名 / IP" required>
            <button class="btn ghost small" type="submit">关联溯源与打击</button>
          </form>`);
        $("#risk-quick-graph")?.addEventListener("submit", e => {
          e.preventDefault();
          const tp = $("#rq-type").value;
          const vl = $("#rq-val").value.trim();
          if (vl) openPreciseStrikeDialog(tp, vl);
        });

        root.innerHTML = String(html`
          <nav class="segmented" aria-label="${t("nav.risk")}">
            ${RISK_TABS.map(tab => html`<a class="${view === tab ? "active" : ""}"
              aria-current="${view === tab ? "page" : "false"}" href="${tab === "cases" ? "#/risk" : `#/risk?view=${tab}`}">${t(`risk.tab.${tab}`)}</a>`)}
          </nav>
          <div id="risk-body"></div>`);
        const body = $("#risk-body", root);
        if (view === "cases") renderRiskCases(body);
        else if (view === "rules") renderIdentityBlocks(body);
        else if (view === "allowlist") renderRiskAllowlist(body);
        else if (view === "engine") renderRiskEngine(body);
        else if (view === "events") renderRiskEvents(body);
        else if (view === "audits") renderRiskAudits(body);
        else renderRiskGroups(body);
      }

      function renderRiskCases(host) {
        const data = riskState.casesData || { open_count: 0, cases: [], rules: [] };
        const cases = data.cases || [];
        const rules = data.rules || [];
        const f = riskState.caseFilter;

        host.innerHTML = String(html`
          <div class="split">
            <section class="panel">
              <div class="panel-head">
                <div>
                  <h3>风控待审工单队列</h3>
                  <span class="muted small">同一规则与主目标自动去重归并 · 待审核 ${data.open_count || 0} 单</span>
                </div>
              </div>
              <div class="toolbar">
                <select id="rc-status">
                  ${option("open", "待审核", f.status)}
                  ${option("resolved_action", "已处置", f.status)}
                  ${option("dismissed", "已忽略", f.status)}
                  ${option("all", "全部状态", f.status)}
                </select>
                <select id="rc-severity">
                  ${option("", "全部级别", f.severity)}
                  ${option("high", "高危", f.severity)}
                  ${option("medium", "中危", f.severity)}
                  ${option("low", "低危", f.severity)}
                </select>
                <select id="rc-rule">
                  ${option("", "全部规则", f.rule)}
                  ${rules.map(r => option(r.id, `${r.group_id} · ${r.name}`, f.rule))}
                </select>
              </div>
              ${cases.length ? html`
                <div class="table-wrap">
                  <table>
                    <thead>
                      <tr>
                        <th>工单摘要</th>
                        <th>主目标</th>
                        <th class="w-sm">级别</th>
                        <th class="w-md">命中统计</th>
                        <th class="w-md">自动动作</th>
                        <th class="w-md">最近触发</th>
                      </tr>
                    </thead>
                    <tbody>
                      ${cases.map(c => html`
                        <tr class="clickable ${riskState.selectedCase?.id === c.id ? "selected" : ""}" data-case-id="${c.id}">
                          <td><strong>${c.summary}</strong><div class="muted small">${c.rule_id}</div></td>
                          <td>${chip(TARGET_LABELS[c.primary_type] || c.primary_type, "subtle")} <code class="mono">${c.primary_value}</code></td>
                          <td>${chip(c.severity === "high" ? "高危" : c.severity === "medium" ? "中危" : "低危", c.severity === "high" ? "bad" : c.severity === "medium" ? "warn" : "subtle")}</td>
                          <td class="mono">${c.hit_count} 次 / ${c.window_minutes}m</td>
                          <td>${c.auto_action ? chip(c.auto_action, "warn") : html`<span class="muted small">仅告警</span>`}</td>
                          <td class="muted small">${fmt.unix(c.updated_at)}</td>
                        </tr>`)}
                    </tbody>
                  </table>
                </div>` : emptyState("当前筛选条件下没有风控工单。")}
            </section>
            <section class="panel editor" id="rc-inspector">${renderCaseInspector()}</section>
          </div>`);

        const reloadCases = async () => {
          riskState.casesData = await api("/admin/api/risk/cases", { query: riskState.caseFilter });
          if (riskState.selectedCase) {
            riskState.selectedCase = (riskState.casesData.cases || []).find(c => c.id === riskState.selectedCase.id) || null;
          }
          renderRiskCases(host);
        };

        $("#rc-status", host).addEventListener("change", ev => { riskState.caseFilter.status = ev.currentTarget.value; reloadCases(); });
        $("#rc-severity", host).addEventListener("change", ev => { riskState.caseFilter.severity = ev.currentTarget.value; reloadCases(); });
        $("#rc-rule", host).addEventListener("change", ev => { riskState.caseFilter.rule = ev.currentTarget.value; reloadCases(); });

        on(host, "[data-case-id]", "click", async ev => {
          const id = Number(ev.currentTarget.dataset.caseId);
          riskState.selectedCase = cases.find(c => c.id === id) || null;
          riskState.caseGraph = null;
          for (const row of $$("[data-case-id]", host)) row.classList.toggle("selected", row === ev.currentTarget);
          const inspector = $("#rc-inspector", host);
          if (inspector) {
            inspector.innerHTML = String(renderCaseInspector());
            bindCaseInspector(inspector, reloadCases);
          }
          if (riskState.selectedCase) {
            try {
              riskState.caseGraph = await api("/admin/api/risk/entity-graph", {
                query: { type: riskState.selectedCase.primary_type, value: riskState.selectedCase.primary_value }
              });
              if (riskState.selectedCase?.id === id && $("#rc-inspector", host)) {
                $("#rc-inspector", host).innerHTML = String(renderCaseInspector());
                bindCaseInspector($("#rc-inspector", host), reloadCases);
              }
            } catch { /* non-fatal */ }
          }
        });
        bindCaseInspector($("#rc-inspector", host), reloadCases);
      }

      function renderCaseInspector() {
        const c = riskState.selectedCase;
        if (!c) {
          return html`
            <div class="panel-head"><h3>工单复核与两跳关联溯源</h3></div>
            <div class="panel-body stack">
              <p class="muted">在左侧选择一条风控工单，查看完整命中证据链、最近观测时间线及两跳「账号—设备—IP」关联关系。</p>
              <div class="notice">
                <strong>防误杀设计原则</strong>：主目标与同设备账号属强关联；同出口 IP 可能包含校园网或家宽 NAT 下的其他正常玩家，精准打击弹窗默认不勾选同 IP 账号。
              </div>
            </div>`;
        }

        const g = riskState.caseGraph;
        return html`
          <div class="panel-head">
            <div>
              <h3>${c.summary}</h3>
              <div class="muted small">${c.rule_id} · 创建于 ${fmt.unix(c.created_at)}</div>
            </div>
            ${chip(c.status === "open" ? "待审核" : c.status === "resolved_action" ? "已处置" : "已忽略", c.status === "open" ? "warn" : "good")}
          </div>
          <div class="panel-body stack">
            <div class="kv-grid">
              ${kv("主目标", `${TARGET_LABELS[c.primary_type] || c.primary_type}: ${c.primary_value}`, { mono: true })}
              ${kv("统计窗口", `${c.window_minutes} 分钟内命中 ${c.hit_count} 次`)}
              ${kv("自动处置", c.auto_action || "未触发（仅告警）")}
              ${c.handle_note ? kv("复核备注", `${c.handle_decision} · ${c.handle_note}`) : ""}
            </div>

            ${c.involved_uids?.length ? html`
              <div>
                <div class="section-title">涉及账号 (${c.involved_uids.length})</div>
                <div class="chip-list" style="margin-top:6px">
                  ${c.involved_uids.map(uid => html`<button type="button" class="chip clickable mono" data-inspect-uid="${uid}">UID ${uid}</button>`)}
                </div>
              </div>` : ""}

            ${c.evidence_values?.length ? html`
              <div>
                <div class="section-title">取证记录</div>
                <div class="chip-list" style="margin-top:6px">
                  ${c.evidence_values.map(val => chip(val, "subtle"))}
                </div>
              </div>` : ""}

            ${c.recent_observations?.length ? html`
              <details>
                <summary class="small muted" style="cursor:pointer">最近观测时间线 (${c.recent_observations.length})</summary>
                <div class="stack" style="margin-top:6px">
                  ${c.recent_observations.map(o => html`<div class="small mono muted">${fmt.unix(o.timestamp)} · 累计 ${o.count} 次 · ${o.actor} ${o.ip ? `(${o.ip})` : ""}</div>`)}
                </div>
              </details>` : ""}

            ${g ? html`
              <div style="border-top:1px solid var(--line);padding-top:10px" class="stack">
                <div class="section-title">两跳关联速览</div>
                <div class="small">强关联同设备账号：<strong>${g.same_device_accounts.length}</strong> 个 · 关联设备：<strong>${g.associated_devices.length}</strong> 台 · 同出口 IP 弱关联：<strong>${g.same_ip_accounts.length}</strong> 个</div>
              </div>` : ""}

            ${c.status === "open" ? html`
              <div class="actions" style="border-top:1px solid var(--line);padding-top:12px">
                <button class="btn primary small" type="button" id="rc-act-strike">关联精准打击</button>
                ${c.rule_id === "r4_ghost_reg" && c.involved_uids?.length ? html`<button class="btn danger small" type="button" id="rc-act-ghost">批量暂停囤积号 (${c.involved_uids.length})</button>` : ""}
                <button class="btn ghost small" type="button" id="rc-act-allow">加白名单并结单</button>
                <button class="btn ghost small" type="button" id="rc-act-ignore">忽略误报</button>
              </div>` : ""}
          </div>`;
      }

      function bindCaseInspector(host, reloadCases) {
        if (!host) return;
        const c = riskState.selectedCase;
        on(host, "[data-inspect-uid]", "click", ev => navigate("accounts", { id: ev.currentTarget.dataset.inspectUid, tab: "gm" }));
        if (!c || c.status !== "open") return;

        $("#rc-act-strike", host)?.addEventListener("click", () => {
          openPreciseStrikeDialog(c.primary_type, c.primary_value, c, reloadCases);
        });
        $("#rc-act-ghost", host)?.addEventListener("click", async ev => {
          const reason = await confirmDialog({
            title: `批量暂停 ${c.involved_uids.length} 个未进游戏囤积号`,
            input: true,
            inputLabel: "处置原因",
            value: "同 IP 批量注册后长期未进游戏囤积",
            danger: true,
            confirmLabel: "暂停 24 小时"
          });
          if (!reason) return;
          await run(ev.currentTarget, async () => {
            await api(`/admin/api/risk/cases/${c.id}/review`, {
              method: "POST",
              body: { decision: "ghost_accounts", reason: String(reason) }
            });
            state.cache.overview = null;
            accountsState.loaded = false;
            await reloadCases();
          }, "已批量暂停囤积账号并结单");
        });
        $("#rc-act-allow", host)?.addEventListener("click", async ev => {
          const reason = await confirmDialog({
            title: `将 ${c.primary_value} 加入白名单保护`,
            input: true,
            inputLabel: "白名单原因",
            value: "人工核实正常玩家/共享网络豁免",
            confirmLabel: "加入白名单"
          });
          if (!reason) return;
          await run(ev.currentTarget, async () => {
            await api(`/admin/api/risk/cases/${c.id}/review`, {
              method: "POST",
              body: { decision: "allow", reason: String(reason) }
            });
            state.cache.overview = null;
            accountsState.loaded = false;
            await reloadCases();
          }, "已加入白名单并关闭工单");
        });
        $("#rc-act-ignore", host)?.addEventListener("click", async ev => {
          const reason = await confirmDialog({
            title: "忽略该风控工单",
            input: true,
            inputLabel: "忽略说明",
            value: "核实为正常使用，忽略本次告警",
            confirmLabel: "确认忽略"
          });
          if (!reason) return;
          await run(ev.currentTarget, async () => {
            await api(`/admin/api/risk/cases/${c.id}/review`, {
              method: "POST",
              body: { decision: "ignore", reason: String(reason) }
            });
            state.cache.overview = null;
            await reloadCases();
          }, "工单已忽略");
        });
      }

      async function openPreciseStrikeDialog(targetType, targetValue, caseItem = null, onDone = null) {
        let graph;
        try {
          graph = await api("/admin/api/risk/entity-graph", { query: { type: targetType, value: targetValue } });
        } catch (error) {
          toast(errorMessage(error), "bad");
          return;
        }

        const strongSet = new Set((graph.same_device_accounts || []).filter(a => !a.whitelisted).map(a => String(a.uid)));
        const weakSet = new Set();
        const devSet = new Set();
        const devices = (graph.associated_devices || []).filter(d => d.device_key !== graph.primary.value);

        const bodyHtml = html`
          <form id="ps-form" class="stack">
            <div class="row space-between">
              <div class="row">
                ${chip(`主目标 · ${TARGET_LABELS[graph.primary.type] || graph.primary.type}`, "accent")}
                <strong class="mono">${graph.primary.label}</strong>
              </div>
              <span class="chip warn" id="ps-target-count">共选中 ${1 + strongSet.size} 个目标</span>
            </div>

            ${graph.same_device_accounts?.length ? html`
              <section class="panel">
                <div class="panel-head">
                  <strong>共用设备强关联账号（建议连坐 · ${graph.same_device_accounts.length}）</strong>
                  <button type="button" class="btn ghost small" id="ps-clear-strong">取消全选</button>
                </div>
                <div class="panel-body">
                  <div class="selection-box">
                    ${graph.same_device_accounts.map(a => html`
                      <label class="check-row">
                        <input type="checkbox" data-ps-strong="${a.uid}" ${strongSet.has(String(a.uid)) ? "checked" : ""}>
                        <span><strong>${a.username}</strong> <span class="mono muted">(UID ${a.uid} · ${a.score}分)</span></span>
                      </label>`)}
                  </div>
                </div>
              </section>` : ""}

            ${devices.length ? html`
              <section class="panel">
                <div class="panel-head"><strong>同时封锁关联客户端设备指纹（${devices.length}）</strong></div>
                <div class="panel-body">
                  <div class="selection-box">
                    ${devices.map(d => html`
                      <label class="check-row">
                        <input type="checkbox" data-ps-dev="${d.device_key}">
                        <span class="mono small">${d.display_value}${d.platform ? ` (${d.platform})` : ""} · 关联 ${d.account_count} 号</span>
                      </label>`)}
                  </div>
                </div>
              </section>` : ""}

            ${graph.same_ip_accounts?.length ? html`
              <section class="panel">
                <div class="panel-head"><strong>同出口 IP 弱关联账号（默认不勾选，防误杀校园网/宽带 NAT · ${graph.same_ip_accounts.length}）</strong></div>
                <div class="panel-body stack">
                  <div class="notice warn">同一公网出口 IP 下可能存在多名无关正常玩家，请核对登录轨迹后再按需勾选。</div>
                  <div class="selection-box">
                    ${graph.same_ip_accounts.map(p => html`
                      <label class="check-row">
                        <input type="checkbox" data-ps-weak="${p.uid}">
                        <span><strong>${p.username}</strong> <span class="mono muted">(UID ${p.uid} · ${p.ip} 共 ${p.shared_account_count} 号)</span></span>
                      </label>`)}
                  </div>
                </div>
              </section>` : ""}

            <div class="form-grid">
              <label class="field">
                <span>处置动作</span>
                <select id="ps-action">
                  ${option("suspend", "限时暂停冻结", "suspend")}
                  ${option("ban", "封禁（限时或永久）", "suspend")}
                  ${option("restrict_batch", "仅限制一键批量指令", "suspend")}
                  ${graph.primary.type === "ip" || graph.primary.type === "cidr" ? option("block_register_ip", "仅拦截该网络新注册", "suspend") : ""}
                  ${option("watch", "标记重点观察（不拦截登录）", "suspend")}
                </select>
              </label>
              <label class="field">
                <span>生效时长（如 2h、24h、7d；封禁填 0 为永久）</span>
                <input id="ps-duration" value="24h" required>
              </label>
              <label class="field wide">
                <span>处置原因（写入审计日志）</span>
                <input id="ps-reason" required maxlength="240" value="${caseItem ? `风控工单复核处置：${caseItem.summary}` : "风控关联精准处置"}">
              </label>
              <div class="field wide">${toggleSwitch("ps-revoke", true, "同步吊销已保存登录令牌并立即踢出在线会话")}</div>
              <div class="actions wide" style="justify-content:flex-end">
                <button type="button" class="btn ghost" data-dialog-close>${t("common.cancel")}</button>
                <button type="submit" class="btn danger">执行精准打击</button>
              </div>
            </div>
          </form>`;

        openCustomDialog({
          title: "两跳关联溯源与防误杀精准打击",
          wide: true,
          body: bodyHtml,
          bind(dialog, closeDialog) {
            const updateCount = () => {
              const total = 1 + strongSet.size + weakSet.size + devSet.size;
              const badge = $("#ps-target-count", dialog);
              if (badge) badge.textContent = `共选中 ${total} 个目标`;
            };
            on(dialog, "[data-ps-strong]", "change", ev => {
              const v = ev.currentTarget.dataset.psStrong;
              if (ev.currentTarget.checked) strongSet.add(v); else strongSet.delete(v);
              updateCount();
            });
            on(dialog, "[data-ps-weak]", "change", ev => {
              const v = ev.currentTarget.dataset.psWeak;
              if (ev.currentTarget.checked) weakSet.add(v); else weakSet.delete(v);
              updateCount();
            });
            on(dialog, "[data-ps-dev]", "change", ev => {
              const v = ev.currentTarget.dataset.psDev;
              if (ev.currentTarget.checked) devSet.add(v); else devSet.delete(v);
              updateCount();
            });
            $("#ps-clear-strong", dialog)?.addEventListener("click", () => {
              strongSet.clear();
              for (const box of $$("[data-ps-strong]", dialog)) box.checked = false;
              updateCount();
            });
            $("#ps-form", dialog).addEventListener("submit", async ev => {
              ev.preventDefault();
              const targets = [
                { type: graph.primary.type, value: graph.primary.value },
                ...[...strongSet, ...weakSet].map(uid => ({ type: "account", value: uid })),
                ...[...devSet].map(dk => ({ type: "device", value: dk }))
              ];
              const enforcement = {
                targets,
                action: $("#ps-action", dialog).value,
                duration: $("#ps-duration", dialog).value.trim(),
                reason: $("#ps-reason", dialog).value.trim(),
                revoke_tokens: $("#ps-revoke", dialog).checked
              };
              await run($("button[type=submit]", ev.currentTarget), async () => {
                if (caseItem) {
                  await api(`/admin/api/risk/cases/${caseItem.id}/review`, {
                    method: "POST",
                    body: { decision: "action", reason: enforcement.reason, enforcement }
                  });
                } else {
                  await api("/admin/api/risk/enforce", { method: "POST", body: enforcement });
                }
                accountsState.loaded = false;
                state.cache.overview = null;
                closeDialog();
                if (onDone) await onDone();
                else if (state.activeModule === "risk") await activateModule("risk", state.moduleParams, { force: true });
              }, "精准打击已生效");
            });
          }
        });
      }

      function renderRiskAllowlist(host) {
        const items = riskState.allowData?.items || [];
        host.innerHTML = String(html`
          <div class="split">
            <section class="panel">
              <div class="panel-head">
                <h3>风控白名单保护 (${items.length})</h3>
                <span class="muted small">账号白名单豁免共享网络/设备误封与自动风控；显式手动封号仍优先</span>
              </div>
              ${items.length ? html`
                <div class="table-wrap">
                  <table>
                    <thead><tr><th>类型</th><th>目标</th><th>说明</th><th>添加时间</th><th class="w-actions"></th></tr></thead>
                    <tbody>
                      ${items.map(item => html`
                        <tr>
                          <td>${chip(TARGET_LABELS[item.target_type] || item.target_type, "good")}</td>
                          <td class="mono">${item.label || item.target_value}</td>
                          <td>${item.reason || "-"}</td>
                          <td class="muted small">${fmt.unix(item.created_at)}</td>
                          <td class="row-actions"><button class="btn ghost small" type="button" data-del-allow="${item.id}">${t("common.remove")}</button></td>
                        </tr>`)}
                    </tbody>
                  </table>
                </div>` : emptyState("当前暂无白名单条目。")}
            </section>
            <section class="panel editor">
              <div class="panel-head"><h3>添加白名单豁免</h3></div>
              <form id="allow-form" class="panel-body form-grid">
                <label class="field">
                  <span>豁免维度</span>
                  <select id="al-type">
                    ${option("account", "账号 (UID 或用户名)", "account")}
                    ${option("ip", "公网 IP 地址", "account")}
                    ${option("cidr", "CIDR 网段 (如校园网出口)", "account")}
                    ${option("device", "客户端设备 ID / 指纹", "account")}
                  </select>
                </label>
                <label class="field">
                  <span>目标值</span>
                  <input id="al-val" required placeholder="如 10001 / 203.0.113.0/24">
                </label>
                <label class="field wide">
                  <span>豁免原因</span>
                  <input id="al-reason" required maxlength="200" placeholder="如：服主测试号 / 校园网共享出口">
                </label>
                <div class="actions wide"><button class="btn primary" type="submit">加入白名单</button></div>
              </form>
            </section>
          </div>`);

        $("#allow-form", host).addEventListener("submit", async ev => {
          ev.preventDefault();
          await run($("button[type=submit]", ev.currentTarget), async () => {
            await api("/admin/api/risk/allowlist", {
              method: "POST",
              body: {
                target_type: $("#al-type", host).value,
                target_value: $("#al-val", host).value.trim(),
                reason: $("#al-reason", host).value.trim()
              }
            });
            accountsState.loaded = false;
            await activateModule("risk", { view: "allowlist" }, { force: true });
          }, "已加入白名单");
        });

        on(host, "[data-del-allow]", "click", async ev => {
          const id = ev.currentTarget.dataset.delAllow;
          await run(ev.currentTarget, async () => {
            await api(`/admin/api/risk/allowlist/${id}`, { method: "DELETE" });
            accountsState.loaded = false;
            await activateModule("risk", { view: "allowlist" }, { force: true });
          }, "已移除白名单");
        });
      }

      function renderRiskEngine(host) {
        const data = riskState.rulesData || { policy: {}, rules: [] };
        const policy = data.policy || {};
        const rules = data.rules || [];

        host.innerHTML = String(html`
          <div class="stack">
            ${renderRiskPolicyPanel(policy)}
            <section class="panel">
              <div class="panel-head">
                <div>
                  <h3>R1–R4 原子风控规则矩阵</h3>
                  <span class="muted small">自动处置阈值填 0 表示「仅生成待审工单告警，不自动拦截」</span>
                </div>
              </div>
              <div class="table-wrap">
                <table>
                  <thead>
                    <tr>
                      <th>规则</th>
                      <th>启用</th>
                      <th class="w-sm">窗口(分)</th>
                      <th class="w-sm">告警阈值</th>
                      <th class="w-sm">自动阈值</th>
                      <th class="w-md">自动动作</th>
                      <th class="w-sm">时长(小时)</th>
                      <th class="w-actions"></th>
                    </tr>
                  </thead>
                  <tbody>
                    ${rules.map(r => html`
                      <tr data-rule-row="${r.id}">
                        <td><strong>${r.group_id} · ${r.name}</strong><div class="mono muted small">${r.id}</div></td>
                        <td><input type="checkbox" data-rf="enabled" ${r.enabled ? "checked" : ""}></td>
                        <td><input type="number" class="compact" data-rf="window" min="1" max="4320" value="${r.window_minutes}"></td>
                        <td><input type="number" class="compact" data-rf="alert" min="1" max="1000" value="${r.alert_threshold}"></td>
                        <td><input type="number" class="compact" data-rf="auto" min="0" max="1000" value="${r.auto_threshold}"></td>
                        <td class="mono small">${r.auto_action || "仅告警"}</td>
                        <td><input type="number" class="compact" data-rf="hours" min="1" max="8760" value="${r.auto_duration_hours}"></td>
                        <td class="row-actions"><button class="btn primary small" type="button" data-save-rule="${r.id}">${t("common.save")}</button></td>
                      </tr>`)}
                  </tbody>
                </table>
              </div>
            </section>
          </div>`);

        bindRiskPolicyPanel(host);
        on(host, "[data-save-rule]", "click", async ev => {
          const ruleId = ev.currentTarget.dataset.saveRule;
          const row = $(`[data-rule-row="${ruleId}"]`, host);
          if (!row) return;
          await run(ev.currentTarget, async () => {
            await api(`/admin/api/risk/rules/${encodeURIComponent(ruleId)}`, {
              method: "PUT",
              body: {
                enabled: $('[data-rf="enabled"]', row).checked,
                window_minutes: Number($('[data-rf="window"]', row).value),
                alert_threshold: Number($('[data-rf="alert"]', row).value),
                auto_threshold: Number($('[data-rf="auto"]', row).value),
                auto_duration_hours: Number($('[data-rf="hours"]', row).value)
              }
            });
          }, "规则已更新");
        });
      }

      function renderRiskEvents(host) {
        const events = riskState.eventsData?.events || [];
        const f = riskState.eventFilter;
        host.innerHTML = String(html`
          <section class="panel">
            <div class="panel-head"><h3>实时认证、设备与风控信号流水</h3></div>
            <form id="re-filter-form" class="toolbar">
              <input id="re-uid" type="number" min="1" style="width:110px" placeholder="UID" value="${f.uid}">
              <input id="re-ip" placeholder="IP 地址" style="width:150px" value="${f.ip}">
              <input id="re-dev" placeholder="设备指纹关键字" style="width:160px" value="${f.device}">
              <select id="re-res">
                ${option("", "全部结果", f.result)}
                ${option("success", "成功", f.result)}
                ${option("failed", "密码错误", f.result)}
                ${option("rate_limited", "触发限流", f.result)}
                ${option("attempt", "批量指令", f.result)}
              </select>
              <button class="btn primary small" type="submit">检索流水</button>
            </form>
            ${events.length ? html`
              <div class="table-wrap">
                <table>
                  <thead><tr><th class="w-lg">时间</th><th>渠道</th><th>账号</th><th>IP / 网段</th><th>设备</th><th>结果</th></tr></thead>
                  <tbody>
                    ${events.map(e => html`
                      <tr>
                        <td class="mono muted">${fmt.unix(e.timestamp)}</td>
                        <td class="mono">${e.source}</td>
                        <td>${e.uid > 0 ? html`<button class="link-button mono" type="button" data-ev-uid="${e.uid}">UID ${e.uid}</button>` : "-"} ${e.username ? html`<span class="muted">(${e.username})</span>` : ""}</td>
                        <td class="mono">${e.ip ? html`<button class="link-button mono" type="button" data-ev-ip="${e.ip}">${e.ip}</button>` : "-"} ${e.subnet ? html`<span class="muted small">${e.subnet}</span>` : ""}</td>
                        <td class="mono small">${e.device_label || (e.device_key ? e.device_key.slice(0, 16) + "…" : "-")}</td>
                        <td>${chip(e.result, e.result === "success" ? "good" : e.result === "attempt" ? "warn" : "bad")} ${e.detail ? html`<span class="muted small">${e.detail}</span>` : ""}</td>
                      </tr>`)}
                  </tbody>
                </table>
              </div>` : emptyState("没有匹配的认证或风控事件。")}
          </section>`);

        $("#re-filter-form", host).addEventListener("submit", async ev => {
          ev.preventDefault();
          riskState.eventFilter = {
            uid: $("#re-uid", host).value.trim(),
            ip: $("#re-ip", host).value.trim(),
            device: $("#re-dev", host).value.trim(),
            source: "",
            result: $("#re-res", host).value
          };
          riskState.eventsData = await api("/admin/api/risk/events", { query: riskState.eventFilter });
          renderRiskEvents(host);
        });
        on(host, "[data-ev-uid]", "click", ev => openPreciseStrikeDialog("account", ev.currentTarget.dataset.evUid));
        on(host, "[data-ev-ip]", "click", ev => openPreciseStrikeDialog("ip", ev.currentTarget.dataset.evIp));
      }

      function renderRiskPolicyPanel(policy) {
        return html`
          <section class="panel">
            <div class="panel-head">
              <h3>${t("risk.policy_title")}</h3>
            </div>
            <form id="risk-policy-form" class="panel-body form-grid">
              <div class="field">${toggleSwitch("rp-enabled", policy.enabled, t("risk.field.enabled"))}</div>
              <div class="field">${toggleSwitch("rp-auto-restrict", policy.auto_restrict_batch, t("risk.field.auto_restrict"))}</div>
              <label class="field">
                <span>${t("risk.field.restrict_score")}</span>
                <input id="rp-restrict-score" type="number" min="20" max="100" value="${policy.restrict_batch_score ?? 65}">
              </label>
              <div class="field">${toggleSwitch("rp-auto-ban", policy.auto_ban_enabled, t("risk.field.auto_ban"))}</div>
              <label class="field">
                <span>${t("risk.field.ban_score")}</span>
                <input id="rp-ban-score" type="number" min="40" max="100" value="${policy.auto_ban_score ?? 85}">
              </label>
              <label class="field">
                <span>${t("risk.field.ban_duration")}</span>
                <input id="rp-ban-duration" type="text" value="${policy.auto_ban_duration ?? "7d"}" placeholder="7d / 24h / 0">
              </label>
              <label class="field">
                <span>${t("risk.field.device_threshold")}</span>
                <input id="rp-dev-threshold" type="number" min="2" max="50" value="${policy.device_shared_threshold ?? 3}">
              </label>
              <label class="field">
                <span>${t("risk.field.ip_burst")}</span>
                <div class="input-row">
                  <input id="rp-ip-window" type="number" min="1" max="1440" value="${policy.ip_burst_window_minutes ?? 60}" title="${t("risk.field.ip_window")}">
                  <input id="rp-ip-threshold" type="number" min="2" max="100" value="${policy.ip_burst_threshold ?? 3}" title="${t("risk.field.ip_count")}">
                </div>
              </label>
              <div class="field wide">${toggleSwitch("rp-block-device", policy.auto_block_device_on_critical, t("risk.field.block_device"))}</div>
              <div class="actions wide">
                <button class="btn primary" type="submit">${t("common.save")}</button>
              </div>
            </form>
          </section>`;
      }

      function bindRiskPolicyPanel(root) {
        $("#risk-policy-form", root)?.addEventListener("submit", async event => {
          event.preventDefault();
          const btn = $("button[type=submit]", event.currentTarget);
          await run(btn, async () => {
            await api("/admin/api/risk/policy", {
              method: "POST",
              body: {
                enabled: $("#rp-enabled", root).checked,
                auto_restrict_batch: $("#rp-auto-restrict", root).checked,
                restrict_batch_score: Number($("#rp-restrict-score", root).value),
                auto_ban_enabled: $("#rp-auto-ban", root).checked,
                auto_ban_score: Number($("#rp-ban-score", root).value),
                auto_ban_duration: $("#rp-ban-duration", root).value.trim(),
                device_shared_threshold: Number($("#rp-dev-threshold", root).value),
                ip_burst_window_minutes: Number($("#rp-ip-window", root).value),
                ip_burst_threshold: Number($("#rp-ip-threshold", root).value),
                auto_block_device_on_critical: $("#rp-block-device", root).checked
              }
            });
            state.cache.overview = null;
          }, t("common.saved"));
        });
      }

      function renderRiskDetailPanel() {
        const host = $("#risk-detail-host");
        if (!host) return;

        if (!riskState.selectedUid) {
          host.innerHTML = String(html`
            <div class="panel-head"><h3>${t("risk.model.title")}</h3></div>
            <div class="panel-body"><ol class="evidence-steps">${["context", "preparation", "repeated", "handover"]
              .map(stage => html`<li>${t(`risk.stage.${stage}`)}</li>`)}</ol>
              <p>${t("risk.explain.context")}</p><span class="muted">${t("risk.model.hint")}</span></div>`);
          return;
        }
        if (riskState.detail?.error) {
          host.innerHTML = String(html`<div class="empty bad">${riskState.detail.error}</div>`);
          return;
        }

        const detail = riskState.detail?.data;
        if (!detail || !detail.account) {
          host.innerHTML = String(emptyState(t("risk.select_hint")));
          return;
        }

        const acc = detail.account;
        host.innerHTML = String(html`
          <div class="panel-head">
            <div>
              <h3>${acc.username} <span class="muted mono">· UID ${acc.uid}</span></h3>
              <div class="muted small">${acc.email} ${acc.nickname ? `· ${acc.nickname} (Lv.${acc.level})` : ""}</div>
            </div>
            <div class="row">
              ${scorePill(acc.score, acc.risk_level)}
              <button class="btn primary small" type="button" id="rd-precise">两跳关联精准打击</button>
              <button class="btn ghost small" type="button" data-open-acc="${acc.uid}">${t("common.open_account")}</button>
            </div>
          </div>

          <div class="panel-body stack">
            <div class="evidence-model">
              <span class="section-title">${t("risk.model.title")}</span>
              <ol class="evidence-steps">${["context", "preparation", "repeated", "handover"].map(stage =>
                html`<li class="${acc.evidence_stage === stage ? "current" : ""}">${t(`risk.stage.${stage}`)}</li>`)}</ol>
              <p>${t(`risk.explain.${acc.evidence_stage}`, { count: acc.prepared_on_device })}</p>
              ${acc.preparation_device ? kv(t("risk.graph.device"), acc.preparation_device, { mono: true }) : ""}
            </div>
            <div class="actions">
              ${acc.manual_state !== 1
                ? html`<button class="btn ghost small" type="button" id="rd-whitelist">${t("risk.action.whitelist")}</button>`
                : html`<button class="btn ghost small" type="button" id="rd-reset-state">${t("risk.action.exit_whitelist")}</button>`}
              ${acc.batch_restricted
                ? html`<button class="btn ghost small" type="button" id="rd-unrestrict">${t("risk.action.unrestrict")}</button>`
                : ""}
              ${acc.manual_state !== 2 && acc.manual_state !== 1
                ? html`<button class="btn ghost small" type="button" id="rd-watch">${t("risk.action.watch")}</button>`
                : ""}
              ${!acc.banned
                ? html`<button class="btn danger small" type="button" id="rd-ban">${t("risk.action.ban")}</button>`
                : html`<button class="btn ghost small" type="button" id="rd-unban">${t("risk.action.unban")}</button>`}
            </div>

            <div>
              <div class="section-title">${t("risk.section.factors")}</div>
              ${acc.factors?.length ? html`
                <div class="factor-list" style="margin-top:6px">
                  ${acc.factors.map(f => html`
                    <div class="factor-item">
                      <span>${state.lang === "en" ? t("risk.factor." + f.code, { devices: acc.max_device_peers, registrations: acc.reg_ip_burst_peers, prepared: acc.prepared_on_device, failures: acc.failed_logins }) : f.detail}</span>
                      <strong class="mono bad-text">+${f.points}</strong>
                    </div>`)}
                </div>` : html`<div class="muted small" style="margin-top:6px">${t("risk.no_factors")}</div>`}
            </div>

            <div class="kv-grid">
              ${kv(t("accounts.created_at"), fmt.unix(acc.created_at))}
              ${kv(t("risk.kv.first_batch"), fmt.unix(acc.first_batch_at))}
              ${kv(t("risk.kv.password_change"), fmt.unix(acc.password_change_at))}
              ${kv(t("risk.kv.last_seen"), fmt.unix(acc.last_seen_at))}
              ${kv(t("accounts.registration_ip"), acc.registration_ip || "-", { mono: true })}
              ${kv(t("accounts.last_ip"), acc.last_ip || "-", { mono: true })}
              ${kv(t("risk.kv.commands"), `${acc.total_commands} (${t("risk.kv.batch")}: ${acc.batch_commands})`, { mono: true })}
              ${kv(t("risk.kv.auth_events"), `${t("risk.kv.fail")}: ${acc.failed_logins} / ${t("risk.kv.pwd")}: ${acc.password_changes}`, { mono: true })}
            </div>

            ${(detail.device_ids?.length || detail.ip_addresses?.length) ? html`
              <div>
                <div class="section-title">${t("blocks.records")}</div>
                <div class="chip-list" style="margin-top:6px">
                  ${(detail.device_ids || []).map(dev => html`
                    <span class="chip mono">${dev} <button class="link-button small" type="button" data-block-dev="${dev}">[${t("blocks.block_device")}]</button></span>`)}
                  ${(detail.ip_addresses || []).map(ip => html`
                    <span class="chip subtle mono">${ip}</span>`)}
                </div>
              </div>` : ""}
          </div>`);

        $("#rd-precise", host)?.addEventListener("click", () => openPreciseStrikeDialog("account", String(acc.uid), null, () => refreshRiskAll(acc.uid)));
        $("[data-open-acc]", host)?.addEventListener("click", () => navigate("accounts", { id: acc.uid }));
        on(host, "[data-block-dev]", "click", async event => {
          const dev = event.currentTarget.dataset.blockDev;
          if (!await confirmDialog({ title: t("blocks.block_device"), message: t("blocks.confirm", { value: dev }), danger: true, confirmLabel: t("blocks.block_device") })) return;
          await run(event.currentTarget, async () => {
            await api("/admin/api/identity-blocks", { method: "POST", body: { kind: "device", value: dev, reason: `关联风控账号 UID ${acc.uid}`, permanent: true } });
            await refreshRiskAll(acc.uid);
          }, t("blocks.saved"));
        });

        $("#rd-whitelist", host)?.addEventListener("click", async event => {
          await run(event.currentTarget, async () => {
            await api(`/admin/api/risk/accounts/${acc.uid}/state`, { method: "POST", body: { manual_state: 1, unban: true } });
            await refreshRiskAll(acc.uid);
          }, t("common.saved"));
        });
        $("#rd-reset-state", host)?.addEventListener("click", async event => {
          await run(event.currentTarget, async () => {
            await api(`/admin/api/risk/accounts/${acc.uid}/state`, { method: "POST", body: { manual_state: 0 } });
            await refreshRiskAll(acc.uid);
          }, t("common.saved"));
        });
        $("#rd-watch", host)?.addEventListener("click", async event => {
          await run(event.currentTarget, async () => {
            await api(`/admin/api/risk/accounts/${acc.uid}/state`, { method: "POST", body: { manual_state: 2 } });
            await refreshRiskAll(acc.uid);
          }, t("common.saved"));
        });
        $("#rd-unrestrict", host)?.addEventListener("click", async event => {
          await run(event.currentTarget, async () => {
            await api(`/admin/api/risk/accounts/${acc.uid}/state`, { method: "POST", body: { lift_restrictions: true } });
            await refreshRiskAll(acc.uid);
          }, t("common.saved"));
        });
        $("#rd-ban", host)?.addEventListener("click", async event => {
          const reason = await confirmDialog({ title: `${t("risk.action.ban")} UID ${acc.uid}`, input: true, inputLabel: t("common.reason"), value: `风控异常处置（评分 ${acc.score}）`, danger: true, confirmLabel: t("risk.action.ban") });
          if (!reason) return;
          await run(event.currentTarget, async () => {
            await api(`/admin/api/accounts/${acc.uid}/ban`, { method: "POST", body: { reason: String(reason), permanent: true } });
            await refreshRiskAll(acc.uid);
          }, t("common.saved"));
        });
        $("#rd-unban", host)?.addEventListener("click", async event => {
          await run(event.currentTarget, async () => {
            await api(`/admin/api/risk/accounts/${acc.uid}/state`, { method: "POST", body: { lift_restrictions: true, unban: true } });
            await refreshRiskAll(acc.uid);
          }, t("common.saved"));
        });
      }

      function renderRiskAudits(host) {
        const audits = riskState.data?.audits || [];
        host.innerHTML = String(html`
          <section class="panel">
            <div class="panel-head">
              <h3>${t("risk.tab.audits")}</h3>
              ${audits.length ? html`<button class="btn ghost small" type="button" id="risk-clear-audits">${t("common.clear")}</button>` : ""}
            </div>
            ${audits.length ? html`
              <div class="table-wrap" tabindex="0">
                <table>
                  <thead>
                    <tr>
                      <th class="w-lg">${t("risk.audit.time")}</th>
                      <th class="w-md">${t("risk.audit.action")}</th>
                      <th class="w-uid">UID</th>
                      <th class="w-sm">${t("risk.col.score")}</th>
                      <th>${t("risk.audit.summary")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    ${audits.map(a => html`
                      <tr>
                        <td class="mono muted">${fmt.unix(a.created_at)}</td>
                        <td>${chip(a.action, a.source === "auto" ? "warn" : "subtle")}</td>
                        <td class="mono">${a.target_uid || "-"} ${a.username ? html`<span class="muted">(${a.username})</span>` : ""}</td>
                        <td class="mono">${a.score || "-"}</td>
                        <td>${a.summary}</td>
                      </tr>`)}
                  </tbody>
                </table>
              </div>` : emptyState(t("risk.no_audits"))}
          </section>`);

        $("#risk-clear-audits", host)?.addEventListener("click", async event => {
          if (!await confirmDialog({ title: t("common.clear"), message: t("risk.confirm.clear_audits"), danger: true, confirmLabel: t("common.clear") })) return;
          await run(event.currentTarget, async () => {
            await api("/admin/api/risk/audits/clear", { method: "POST" });
            if (state.activeModule === "risk" && riskState.view === "audits") await activateModule("risk", state.moduleParams);
          }, t("common.done"));
        });
      }

      async function refreshRiskAll(uid) {
        accountsState.loaded = false;
        state.cache.overview = null;
        if (state.activeModule === "risk" && riskState.selectedUid === uid)
          await activateModule("risk", state.moduleParams);
      }

""";
    }
}
