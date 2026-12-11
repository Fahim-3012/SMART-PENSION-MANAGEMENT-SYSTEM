import { Link, useNavigate } from "react-router-dom";
import {
  AlertTriangle, Banknote, Building2, ClipboardCheck, ClipboardX, FileCheck2, FileStack, FileX2, FolderKanban, HeartHandshake, MessageSquareWarning,
  Receipt, ScanFace, Users, Wallet,
} from "lucide-react";
import { adminApi } from "../../api/services";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { Card, DataTable, ErrorState, PageHeader, SkeletonCards, StatCard, StatusBadge } from "../../components/ui";
import { DonutChart, GroupedBarChart } from "../../components/charts/Charts";

export default function AdminDashboardPage() {
  const { t, formatMoney, formatNumber, formatDate } = useI18n();
  const navigate = useNavigate();
  const { data: d, error, reload } = useApi(() => adminApi.dashboard(), []);
  if (error) return <Card><ErrorState error={error} onRetry={reload} /></Card>;
  if (!d) return <SkeletonCards count={12} />;

  const todo = [
    { label: t("adm.pendingApps"), value: d.pendingApplications, to: "/admin/applications", icon: FolderKanban },
    { label: t("adm.pendingClaims"), value: d.pendingClaims, to: "/admin/claims", icon: ClipboardCheck },
    { label: t("nav.claimPayments"), value: d.pendingClaimPayouts, to: "/admin/claim-payments", icon: Receipt },
    { label: t("adm.pendingKyc"), value: d.pendingKyc, to: "/admin/identity", icon: ScanFace },
    { label: t("adm.pendingBank"), value: d.pendingBankVerifications, to: "/admin/bank-verifications", icon: Building2 },
    { label: t("adm.pendingNominees"), value: d.pendingNominees, to: "/admin/nominees", icon: HeartHandshake },
    { label: t("adm.openComplaints"), value: d.openComplaints, to: "/admin/complaints", icon: MessageSquareWarning },
  ];

  return (
    <div className="stack-lg">
      <PageHeader title={t("adm.welcome")} subtitle={t("adm.sub")} />
      <div className="grid grid-4">
        <StatCard index={0} label={t("adm.customers")} value={formatNumber(d.totalCustomers)} icon={Users} tone="secondary" to="/admin/customers"
          hint={t("adm.newThisMonth", { n: d.newCustomersThisMonth })} />
        <StatCard index={1} label={t("adm.activePolicies")} value={formatNumber(d.activePolicies)} icon={FileStack} tone="info" to="/admin/policies" />
        <StatCard index={2} label={t("adm.pendingApps")} value={formatNumber(d.pendingApplications)} icon={FolderKanban} tone="warning" to="/admin/applications" />
        <StatCard index={3} label={t("adm.approvedPolicies")} value={formatNumber(d.approvedPolicies)} icon={FileCheck2} tone="primary"
          hint={`${t("adm.rejectedPolicies")}: ${formatNumber(d.rejectedPolicies)}`} />
        <StatCard index={4} label={t("adm.premiumTotal")} value={formatMoney(d.totalPremiumCollected)} icon={Wallet} tone="accent" to="/admin/premiums"
          hint={t("adm.premiumMonth", { amount: formatMoney(d.premiumThisMonth) })} />
        <StatCard index={5} label={t("adm.pendingPremiums")} value={formatMoney(d.pendingPremiumAmount)} icon={Banknote} tone="warning" to="/admin/premiums"
          hint={`${formatNumber(d.pendingPremiumCount)} · ${t("adm.overdue", { n: d.overduePremiumCount })}`} />
        <StatCard index={6} label={t("adm.totalClaims")} value={formatNumber(d.totalClaims)} icon={ClipboardCheck} tone="info" to="/admin/claims"
          hint={`${t("adm.pendingClaims")}: ${formatNumber(d.pendingClaims)}`} />
        <StatCard index={7} label={t("adm.claimsPaid")} value={formatMoney(d.claimsPaidAmount)} icon={Receipt} tone="secondary" to="/admin/claim-payments"
          hint={t("adm.pendingPayouts", { n: d.pendingClaimPayouts })} />
        <StatCard index={8} label={t("adm.approvedClaims")} value={formatNumber(d.approvedClaims)} icon={FileCheck2} tone="primary" />
        <StatCard index={9} label={t("adm.rejectedClaims")} value={formatNumber(d.rejectedClaims)} icon={ClipboardX} tone="danger" />
        <StatCard index={10} label={t("adm.staff")} value={`${formatNumber(d.activeAgents)} / ${formatNumber(d.activeOfficers)}`} icon={Users} tone="info" to="/admin/agents" />
        <StatCard index={11} label={t("adm.pendingCommission")} value={formatMoney(d.pendingCommission)} icon={FileX2} tone="accent" to="/admin/commissions" />
      </div>

      <div className="grid grid-main">
        <Card title={t("adm.chart")} subtitle={t("adm.chartSub")}>
          <GroupedBarChart data={d.chart} series={[{ key: "premiums", label: t("dash.premiums") }, { key: "claims", label: t("adm.claimsPaid") }]} />
        </Card>
        <Card title={t("adm.todo")}>
          {todo.map((x) => {
            const Icon = x.icon;
            return (
              <Link key={x.to} to={x.to} className="verify-item" style={{ textDecoration: "none", color: "inherit" }}>
                <span className="verify-item__icon" style={{ background: x.value ? "var(--c-warning-50)" : "var(--c-success-50)", color: x.value ? "var(--c-warning)" : "var(--c-success)" }}>
                  {x.value ? <AlertTriangle size={18} aria-hidden /> : <Icon size={18} aria-hidden />}
                </span>
                <span className="grow">{x.label}</span>
                <strong>{formatNumber(x.value)}</strong>
              </Link>
            );
          })}
        </Card>
      </div>

      <div className="grid grid-3">
        <Card title={t("adm.byType")}><DonutChart data={d.policiesByType.map((x) => ({ name: x.name, value: x.count }))} /></Card>
        <Card title={t("adm.byStatus")}><DonutChart data={d.policiesByStatus.map((x) => ({ name: x.name, value: x.count }))} labelFor={(n) => t(`status.${n}`)} /></Card>
        <Card title={t("adm.claimsByStatus")}><DonutChart data={d.claimsByStatus.map((x) => ({ name: x.name, value: x.count }))} labelFor={(n) => t(`status.${n}`)} /></Card>
      </div>

      <div className="grid grid-2">
        <Card flush title={t("adm.recentApps")}>
          <DataTable rows={d.recentApplications} emptyTitle={t("common.noData")} onRowClick={(r) => navigate(`/admin/policies/${r.id}`)} columns={[
            { key: "policyNumber", header: t("pol.number"), render: (r) => <span className="mono">{r.policyNumber}</span> },
            { key: "customerName", header: t("common.customer") },
            { key: "planName", header: t("common.plan") },
            { key: "appliedAt", header: t("common.date"), render: (r) => formatDate(r.appliedAt) },
          ]} />
        </Card>
        <Card flush title={t("adm.recentClaims")}>
          <DataTable rows={d.recentClaims} emptyTitle={t("common.noData")} onRowClick={(r) => navigate(`/admin/claims/${r.id}`)} columns={[
            { key: "claimNumber", header: t("clm.number"), render: (r) => <span className="mono">{r.claimNumber}</span> },
            { key: "customerName", header: t("common.customer") },
            { key: "claimAmount", header: t("clm.claimed"), align: "right", render: (r) => formatMoney(r.claimAmount) },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          ]} />
        </Card>
      </div>
    </div>
  );
}
