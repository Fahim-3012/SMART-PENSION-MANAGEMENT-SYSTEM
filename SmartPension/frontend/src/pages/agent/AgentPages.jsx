import { useState } from "react";
import { Link } from "react-router-dom";
import { Coins, FileStack, HandCoins, TrendingUp, UserPlus, Users, Wallet } from "lucide-react";
import { agentApi } from "../../api/services";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { Button, Card, DataTable, ErrorState, Input, PageHeader, Pagination, SkeletonCards, StatCard, StatusBadge, Tabs } from "../../components/ui";
import { GroupedBarChart } from "../../components/charts/Charts";
import { ReportView } from "../../components/insurance/Widgets";

export function AgentDashboardPage() {
  const { t, formatMoney, formatNumber, formatDate } = useI18n();
  const { data, error, reload } = useApi(() => agentApi.dashboard(), []);
  if (error) return <Card><ErrorState error={error} onRetry={reload} /></Card>;
  if (!data) return <SkeletonCards count={8} />;
  const a = data.agent;
  return (
    <div className="stack-lg">
      <PageHeader title={t("agt.welcome")} subtitle={`${a.fullName} · ${a.agentCode} · ${a.region} · ${t("agt.rate")}: ${a.commissionRatePercent}%`}
        actions={<Button to="/agent/customers?new=1" icon={UserPlus}>{t("agt.addCustomer")}</Button>} />
      <div className="grid grid-4">
        <StatCard index={0} label={t("agt.customers")} value={formatNumber(a.customerCount)} icon={Users} tone="secondary" to="/agent/customers" />
        <StatCard index={1} label={t("agt.activePolicies")} value={formatNumber(a.activePolicyCount)} icon={FileStack} tone="info" to="/agent/policies"
          hint={data.pendingApplications ? `${t("agt.pendingApps")}: ${data.pendingApplications}` : undefined} />
        <StatCard index={2} label={t("agt.premiumMonth")} value={formatMoney(data.premiumThisMonth)} icon={Wallet} tone="accent"
          hint={`${t("agt.soldMonth")}: ${formatNumber(data.policiesSoldThisMonth)}`} />
        <StatCard index={3} label={t("agt.commissionMonth")} value={formatMoney(data.commissionThisMonth)} icon={HandCoins} tone="primary" to="/agent/commissions"
          hint={`${t("agt.commissionPending")}: ${formatMoney(a.commissionPending)}`} />
      </div>
      <Card title={t("agt.chart")} subtitle={t("agt.chartSub")}>
        <GroupedBarChart data={data.chart} series={[{ key: "premiums", label: t("agt.premium") }, { key: "commission", label: t("agt.commission") }]} />
      </Card>
      <div className="grid grid-2">
        <Card title={t("agt.renewals")}>
          <DataTable rows={data.upcomingRenewals} emptyTitle={t("common.noData")} columns={[
            { key: "policyNumber", header: t("pol.number"), render: (r) => <Link to={`/agent/policies/${r.id}`} className="mono">{r.policyNumber}</Link> },
            { key: "customerName", header: t("common.customer") },
            { key: "endDate", header: t("pol.period"), render: (r) => formatDate(r.endDate) },
          ]} />
        </Card>
        <Card title={t("agt.overdue")}>
          <DataTable rows={data.overduePremiums} emptyTitle={t("common.noData")} columns={[
            { key: "policyNumber", header: t("common.policy"), render: (r) => <Link to={`/agent/policies/${r.policyId}`} className="mono">{r.policyNumber}</Link> },
            { key: "customerName", header: t("common.customer") },
            { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
            { key: "amountDue", header: t("pol.amountDue"), align: "right", render: (r) => formatMoney(r.amountDue) },
          ]} />
        </Card>
      </div>
      <Card title={t("agt.recent")} actions={<Button size="sm" variant="ghost" to="/agent/policies">{t("common.viewAll")}</Button>}>
        <DataTable rows={data.recentPolicies} emptyTitle={t("pol.empty")} columns={[
          { key: "policyNumber", header: t("pol.number"), render: (r) => <Link to={`/agent/policies/${r.id}`} className="mono">{r.policyNumber}</Link> },
          { key: "customerName", header: t("common.customer") },
          { key: "planName", header: t("common.plan") },
          { key: "coverageAmount", header: t("plan.coverage"), align: "right", render: (r) => formatMoney(r.coverageAmount) },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
        ]} />
      </Card>
    </div>
  );
}

export function AgentPremiumsPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const [status, setStatus] = useState("Overdue");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => agentApi.premiums({ status, search: q, page, pageSize }), [status, q, page]);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.collections")} subtitle={t("prem.sub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={[
            { value: "Overdue", label: t("prem.overdueTab") }, { value: "open", label: t("prem.upcoming") }, { value: "Paid", label: t("prem.paidTab") },
          ]} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Wallet} emptyTitle={t("prem.empty")} columns={[
          { key: "policyNumber", header: t("common.policy"), render: (r) => <Link to={`/agent/policies/${r.policyId}`} className="mono">{r.policyNumber}</Link> },
          { key: "customerName", header: t("common.customer") },
          { key: "installmentNumber", header: t("pol.inst"), render: (r) => `#${r.installmentNumber}` },
          { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
          { key: "amountDue", header: t("pol.amountDue"), align: "right", render: (r) => formatMoney(r.status === "Paid" ? r.amountPaid : r.amountDue) },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
    </div>
  );
}

export function AgentCommissionsPage() {
  const { t, formatMoney, formatDate, formatNumber } = useI18n();
  const [status, setStatus] = useState("");
  const [page, setPage] = useState(1);
  const pageSize = 20;
  const list = useApi(() => agentApi.commissions({ status, page, pageSize }), [status, page]);
  const dash = useApi(() => agentApi.dashboard(), []);
  const a = dash.data?.agent;
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.commissions")} subtitle={a ? `${t("agt.rate")}: ${formatNumber(a.commissionRatePercent)}%` : undefined} />
      {a && (
        <div className="grid grid-3">
          <StatCard label={t("agt.commission")} value={formatMoney(a.commissionEarned)} icon={Coins} tone="secondary" />
          <StatCard index={1} label={t("agt.commissionPending")} value={formatMoney(a.commissionPending)} icon={HandCoins} tone="accent" />
          <StatCard index={2} label={t("agt.commissionPaid")} value={formatMoney(dash.data.commissionPaid)} icon={TrendingUp} tone="info" />
        </div>
      )}
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["", "Pending", "Paid"].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Coins} columns={[
          { key: "createdAt", header: t("common.date"), render: (r) => formatDate(r.createdAt) },
          { key: "policyNumber", header: t("common.policy"), render: (r) => <Link to={`/agent/policies/${r.policyId}`} className="mono">{r.policyNumber}</Link> },
          { key: "customerName", header: t("common.customer") },
          { key: "installmentNumber", header: t("pol.inst"), render: (r) => (r.installmentNumber ? `#${r.installmentNumber}` : "—") },
          { key: "premiumAmount", header: t("pol.premium"), align: "right", render: (r) => formatMoney(r.premiumAmount) },
          { key: "amount", header: t("agt.commission"), align: "right", render: (r) => <strong>{formatMoney(r.amount)}</strong> },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.payoutReference && <div className="text-xs text-muted mono">{r.payoutReference}</div>}</> },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
    </div>
  );
}

export function AgentReportsPage() {
  const { t } = useI18n();
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.reports")} subtitle={t("agt.sub")} />
      <ReportView api={agentApi} types={[
        { type: "policies", title: "Insurance policy report" }, { type: "premiums", title: "Premium collection report" }, { type: "commissions", title: "Commission report" },
      ]} />
    </div>
  );
}
