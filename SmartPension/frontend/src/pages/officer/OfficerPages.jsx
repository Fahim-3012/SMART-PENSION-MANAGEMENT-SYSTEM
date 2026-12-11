import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { ClipboardCheck, ClipboardList, Inbox, Send, Wallet } from "lucide-react";
import { officerApi } from "../../api/services";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { Card, DataTable, ErrorState, Input, PageHeader, Pagination, SkeletonCards, StatCard, StatusBadge, Tabs } from "../../components/ui";
import { DonutChart } from "../../components/charts/Charts";
import { ReportView } from "../../components/insurance/Widgets";

function claimColumns(t, formatMoney, formatDate) {
  return [
    { key: "claimNumber", header: t("clm.number"), render: (r) => <span className="mono">{r.claimNumber}</span> },
    { key: "customerName", header: t("common.customer"), render: (r) => <><div>{r.customerName}</div><div className="text-xs text-muted">{r.policyNumber}</div></> },
    { key: "category", header: t("clm.category") },
    { key: "claimAmount", header: t("clm.claimed"), align: "right", sortable: true, render: (r) => formatMoney(r.claimAmount) },
    { key: "submittedAt", header: t("status.Submitted"), render: (r) => formatDate(r.submittedAt) },
    { key: "assignedOfficerName", header: t("common.officer"), render: (r) => r.assignedOfficerName || "—" },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
  ];
}

export function OfficerDashboardPage() {
  const { t, formatMoney, formatNumber, formatDate } = useI18n();
  const navigate = useNavigate();
  const { data, error, reload } = useApi(() => officerApi.dashboard(), []);
  if (error) return <Card><ErrorState error={error} onRetry={reload} /></Card>;
  if (!data) return <SkeletonCards count={4} />;
  const o = data.officer;
  return (
    <div className="stack-lg">
      <PageHeader title={t("off.welcome")} subtitle={`${o.fullName} · ${o.officerCode} · ${o.department} · ${t("off.limit", { amount: formatMoney(o.approvalLimit) })}`} />
      <div className="grid grid-4">
        <StatCard index={0} label={t("off.unassigned")} value={formatNumber(data.unassigned)} icon={Inbox} tone="warning" to="/officer/claims" />
        <StatCard index={1} label={t("off.myOpen")} value={formatNumber(data.myOpen)} icon={ClipboardList} tone="info" to="/officer/claims" />
        <StatCard index={2} label={t("off.myRecommended")} value={formatNumber(data.myRecommended)} icon={Send} tone="primary" />
        <StatCard index={3} label={t("off.approvedMonth")} value={formatMoney(data.approvedThisMonth)} icon={Wallet} tone="secondary"
          hint={`${t("off.decidedMonth")}: ${formatNumber(data.decidedThisMonth)}`} />
      </div>
      <div className="grid grid-main">
        <Card flush title={t("off.queue")}>
          <DataTable rows={data.queue} columns={claimColumns(t, formatMoney, formatDate)} emptyIcon={ClipboardCheck} emptyTitle={t("common.noData")}
            onRowClick={(r) => navigate(`/officer/claims/${r.id}`)} />
        </Card>
        <Card title={t("off.statusMix")}>
          <DonutChart data={data.statusCounts.map((s) => ({ name: s.name, value: s.count }))} labelFor={(n) => t(`status.${n}`)} />
        </Card>
      </div>
      <p className="text-sm text-muted"><Link to="/officer/reports">{t("nav.reports")}</Link></p>
    </div>
  );
}

export function OfficerClaimsPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const navigate = useNavigate();
  const [scope, setScope] = useState("queue");
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => officerApi.claims({ scope, status, search: q, page, pageSize }), [scope, status, q, page]);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.claimQueue")} subtitle={t("off.sub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={scope} onChange={(v) => { setScope(v); setStatus(""); setPage(1); }} tabs={[
            { value: "queue", label: t("off.queue") }, { value: "mine", label: t("off.mine") }, { value: "all", label: t("off.all") },
          ]} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        {scope !== "queue" && (
          <div className="toolbar" style={{ paddingTop: 0 }}>
            <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["", "open", "UnderReview", "Recommended", "Approved", "Rejected", "Paid"]
              .map((s) => ({ value: s, label: s === "open" ? t("common.open") : s ? t(`status.${s}`) : t("common.all") }))} />
          </div>
        )}
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} columns={claimColumns(t, formatMoney, formatDate)}
          emptyIcon={ClipboardCheck} emptyTitle={t("common.noData")} onRowClick={(r) => navigate(`/officer/claims/${r.id}`)} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
    </div>
  );
}

export function OfficerReportsPage() {
  const { t } = useI18n();
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.reports")} subtitle={t("off.sub")} />
      <ReportView api={officerApi} types={[{ type: "claims", title: "Claim report" }, { type: "claim-decisions", title: "Approved and rejected claims" }]} />
    </div>
  );
}
