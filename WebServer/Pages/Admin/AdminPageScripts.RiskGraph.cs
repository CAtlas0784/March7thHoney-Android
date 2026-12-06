namespace March7thHoney.WebServer.Pages;

public static partial class AdminPageScripts
{
    private static string RiskGraph() => """
      const reviewCategories = ["handover", "repeated", "restricted", "watch"];

      function riskHref(params, uid) {
        const qs = new URLSearchParams();
        for (const [k, v] of Object.entries(params)) if (v) qs.set(k, v);
        return "#/risk" + (uid ? "/" + encodeURIComponent(uid) : "") + (qs.size ? "?" + qs : "");
      }

      function riskListParams() {
        const { category, listPage } = state.moduleParams;
        return { category: reviewCategories.includes(category) ? category : "", listPage };
      }

      function riskHomeHref() { return riskHref(riskListParams()); }
      function riskGroupHref(group, uid) { return riskHref({ ...riskListParams(), group }, uid); }

      function renderRiskGroups(root) {
        const all = riskState.data.groups;
        const params = riskListParams();
        const selected = params.category;
        const filtered = reviewCategories.filter(c => !selected || c === selected)
          .flatMap(c => all.filter(g => g.category === c));
        const page = paginate(filtered, Number(params.listPage) || 1, 12);

        root.innerHTML = String(html`<section class="panel">
          <div class="panel-head"><div><h3>${t("risk.tab.groups")}</h3>
            <span class="muted small">${t("risk.groups.total", { groups: all.length, members: all.reduce((n, g) => n + g.member_count, 0) })}</span></div>
            <form id="risk-locate" class="row"><input name="uid" type="text" inputmode="numeric" pattern="[1-9][0-9]{0,9}"
              required placeholder="${t("risk.graph.uid")}" aria-label="${t("risk.graph.uid")}">
              <button class="btn small" type="submit">${t("risk.graph.locate")}</button></form>
          </div>
          ${all.length ? html`<div class="toolbar">
            <select id="risk-category" aria-label="${t("common.filter")}">${option("", t("risk.groups.all"), selected)}
              ${reviewCategories.map(c => option(c, t(`risk.group.${c}`), selected))}</select>
            ${pager(page, "risk-list-page")}</div>` : ""}
          ${!page.items.length ? emptyState(t(selected ? "risk.groups.no_match" : "risk.groups.empty")) : ""}
          ${reviewCategories.map(c => {
            const rows = page.items.filter(g => g.category === c);
            if (!rows.length) return "";
            return html`<section class="risk-group-section"><h4>${t(`risk.group.${c}`)}</h4><div class="risk-group-list">
              ${rows.map(g => html`<a class="risk-group-card" href="${riskGroupHref(g.key)}">
                <div><strong class="wrap">${g.label}</strong><span class="muted small">${t("risk.groups.registered", { time: fmt.unix(g.latest_registration) })}</span></div>
                <span class="risk-group-meta">${t("risk.groups.members", { count: g.member_count })} · ${t("risk.groups.score", { score: g.max_score })}</span>
                <span class="risk-open">${t("risk.groups.open")} ›</span></a>`)}
            </div></section>`;
          })}
        </section>`);
        $("#risk-locate", root).addEventListener("submit", e => {
          e.preventDefault();
          navigate("risk", { ...params, id: e.currentTarget.elements.uid.value });
        });
        $("#risk-category", root)?.addEventListener("change", e => navigate("risk", { category: e.currentTarget.value }));
        on(root, "[data-risk-list-page]", "click", e => navigate("risk", { ...params, listPage: e.currentTarget.dataset.riskListPage }));
      }

      function sourceLabel(source) {
        return t((reviewCategories.includes(source.kind) ? "risk.group." : "risk.cluster.") + source.kind);
      }

      function renderRiskGraph(root) {
        const detail = riskState.group;
        if (!detail) {
          root.innerHTML = String(html`<section class="panel">${emptyState(riskState.error)}</section>`);
          return;
        }
        const { group, nodes, sources } = detail;
        const params = state.moduleParams;
        const selected = riskState.selectedUid;
        const selectedIndex = nodes.findIndex(n => n.uid === selected);
        const page = paginate(nodes, selected ? Math.floor(selectedIndex / 7) + 1 : Number(params.page) || 1, 7);
        const ids = new Set(page.items.map(n => n.uid));
        const evidence = paginate(sources.filter(s => s.uids.some(id => ids.has(id))), Number(params.sourcePage) || 1, 6);
        root.innerHTML = String(html`<section class="panel">
          <div class="panel-head"><div><span class="muted small">${t(`risk.group.${group.category}`)}</span>
            <h3 class="wrap">${group.label}</h3></div>
            ${chip(t("risk.groups.members", { count: group.member_count }), "accent")}</div>
          <div class="graph-meta"><strong>${t("risk.tab.graph")}</strong>
            <span class="muted">${t("risk.graph.coverage", { shown: page.items.length, count: nodes.length, sources: evidence.total })}</span>
            ${pager(page, "group-page")}</div>
          <div class="risk-canvas" tabindex="0">${drawRiskGraph(evidence.items, page.items, selected, group.key)}</div>
          <div class="graph-meta"><span class="muted">${t("risk.graph.legend")}</span>
            ${evidence.pages > 1 ? html`<span>${t("risk.graph.source")}</span>${pager(evidence, "source-page")}` : ""}
            ${group.key.startsWith("device:") ? html`<button class="btn ghost small" type="button" id="risk-rule">${t("risk.graph.review_rule")}</button>` : ""}
          </div></section>
          ${selected ? html`<section class="panel" id="risk-detail-host"></section>` : ""}`);
        if (selected) renderRiskDetailPanel();
        on(root, "[data-group-page]", "click", e => navigate("risk", { ...riskListParams(), group: group.key, page: e.currentTarget.dataset.groupPage }));
        on(root, "[data-source-page]", "click", e => navigate("risk", { ...params, sourcePage: e.currentTarget.dataset.sourcePage }));
        $("#risk-rule", root)?.addEventListener("click", () => navigate("risk", {
          view: "rules", kind: "device", ...(group.label === group.key ? { identity_key: group.key } : { value: group.label })
        }));
      }

      function drawRiskGraph(sources, nodes, selected, key) {
        const height = 52 + 58 * Math.max(sources.length, nodes.length);
        const y = (i, n) => 32 + (height - 38) * (i + 0.5) / n;
        const short = s => s.length <= 23 ? s : s.slice(0, 12) + "…" + s.slice(-9);
        return html`<svg viewBox="0 0 640 ${height}" width="640" height="${height}" role="group" aria-label="${t("risk.tab.graph")}">
          <text x="22" y="24" class="graph-axis">${t("risk.graph.source")}</text>
          <text x="434" y="24" class="graph-axis">${t("risk.graph.member")}</text>
          ${sources.map((c, i) => {
            const membership = new Set(c.uids);
            return nodes.map((node, j) => membership.has(node.uid) ? html`<path class="graph-edge ${node.uid === selected ? "selected" : ""}"
              d="M204,${y(i, sources.length)} C306,${y(i, sources.length)} 312,${y(j, nodes.length)} 426,${y(j, nodes.length)}"/>` : "");
          })}
          ${sources.map((c, i) => html`<g transform="translate(20,${y(i, sources.length)})" class="graph-source">
            <title>${sourceLabel(c)}${c.value ? ` · ${c.value}` : ""}</title>
            <rect y="-21" width="184" height="42" rx="6"/><text x="11" y="-2">${sourceLabel(c)}</text>
            <text x="11" y="13" class="graph-id">${c.value ? short(c.value) : t("risk.groups.members", { count: c.uids.length })}</text><circle cx="184" r="4"/></g>`)}
          ${nodes.map((node, i) => {
            const id = node.uid;
            return html`<a href="${riskGroupHref(key, id)}" class="graph-member ${selected === id ? "selected" : ""}" transform="translate(426,${y(i, nodes.length)})"
              aria-label="UID ${id} · ${t(`risk.stage.${node.evidence_stage}`)}">
              <rect y="-21" width="192" height="42" rx="6"/><circle r="4"/>
              <text x="12" y="-2">UID ${id}</text>
              <text x="12" y="13" class="graph-id">${t(`risk.stage.${node.evidence_stage}`)} · ${node.score}</text></a>`;
          })}</svg>`;
      }
      """;
}
