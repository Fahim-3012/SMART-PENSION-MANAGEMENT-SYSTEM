import { Link } from "react-router-dom";
import {
  AlertTriangle, CalendarClock, CheckCircle2, ClipboardCheck, ClipboardPlus, FileStack, HeartHandshake, Landmark, Mail, ScanFace,
  ShieldCheck, ShieldPlus, Wallet,
} from "lucide-react";
import { customerApi } from "../../api/services";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { Alert, Button, Card, DataTable, ErrorState, SkeletonCards, StatCard, StatusBadge } from "../../components/ui";
import { GroupedBarChart } from "../../components/charts/Charts";
import { TypeIcon } from "../../components/insurance/Widgets";
import { greetingKey, localized } from "../../lib/format";
import PensionRecordCard from "../../components/insurance/PensionRecordCard";

function CheckRow({ icon: Icon, label, ok, status, to, action }) {
  const { t } = useI18n();
  return (
    <div className="verify-item">
      <span className="verify-item__icon" style={{ background: ok ? "var(--c-success-50)" : "var(--c-warning-50)", color: ok ? "var(--c-success)" : "var(--c-warning)" }}>
        <Icon size={20} aria-hidden />
      </span>
      <div className="grow">
        <div className="fw-600">{label}</div>
        <StatusBadge status={status} />
      </div>
      {!ok && to && <Button size="sm" variant="outline" to={to}>{action || t("common.view")}</Button>}
      {ok && <CheckCircle2 size={20} color="var(--c-success)" aria-hidden />}
    </div>
  );
}

export default function DashboardPage() {
  const { t, lang, formatMoney, formatDate, formatNumber } = useI18n();
  const { data, error, reload } = useApi(() => customerApi.dashboard(), []);

  if (error) return <Card><ErrorState error={error} onRetry={reload} /></Card>;
  if (!data) return <SkeletonCards count={8} />;
  const p = data.profile;
  const next = data.nextPremium;

  return (
    <div className="stack-lg">
      {p.status !== "Active" && <Alert tone="danger" title={t("dash.suspended")}>{p.statusReason}</Alert>}
      {data.overdueCount > 0 && (
        <Alert tone="danger" icon={AlertTriangle} action={<Button size="sm" to="/app/premiums">{t("pol.payNow")}</Button>}>
          {t("prem.overdueBanner", { n: data.overdueCount })} ({formatMoney(data.overdueAmount)})
        </Alert>
      )}
      {data.pendingApplications > 0 && <Alert tone="info">{t("dash.pendingApps", { n: data.pendingApplications })}</Alert>}

      <section className="hero" aria-label={t("nav.dashboard")}>
        <div style={{ position: "relative", zIndex: 1 }}>
          <div className="hero__label">{t(greetingKey())},</div>
          <h1>{lang === "bn" && p.fullNameBn ? p.fullNameBn : p.fullName}</h1>
          <div className="hero__label mt-4">{t("dash.totalCoverage")}</div>
          <div className="hero__amount">{formatMoney(data.totalCoverage)}</div>
          <div className="hero__chips">
            <span className="hero__chip">{p.customerCode}</span>
            <span className="hero__chip">{t("dash.kycStatus")}: {t(`status.${p.kycStatus}`)}</span>
            {p.agentName && <span className="hero__chip">{t("dash.yourAgent")}: {p.agentName}</span>}
          </div>
        </div>
        <div className="hero__right">
          <div className="hero__label">{t("dash.nextPremium")}</div>
          <div style={{ color: "#fff", fontSize: "1.25rem", fontWeight: 700 }}>{next ? formatMoney(next.amountDue) : t("dash.noUpcoming")}</div>
          {next && <div className="hero__label">{next.policyNumber} · {formatDate(next.dueDate)}</div>}
          <Button variant="accent" to={next ? "/app/premiums" : "/app/plans"} icon={next ? Wallet : ShieldPlus}>
            {next ? t("pol.payNow") : t("nav.plans")}
          </Button>
        </div>
      </section>

      <PensionRecordCard compact />

      <div className="grid grid-4">
        <StatCard index={0} label={t("dash.activePolicies")} value={formatNumber(data.activePolicies)} icon={FileStack} tone="secondary" to="/app/policies" />
        <StatCard index={1} label={t("dash.paidThisYear")} value={formatMoney(data.premiumsPaidThisYear)} icon={Wallet} tone="accent" to="/app/premiums" />
        <StatCard index={2} label={t("dash.openClaims")} value={formatNumber(data.openClaims)} icon={ClipboardCheck} tone="info" to="/app/claims" />
        <StatCard index={3} label={t("dash.claimsPaid")} value={formatMoney(data.claimsPaidTotal)} icon={ShieldCheck} tone="primary" to="/app/claims" />
      </div>

      <div className="grid grid-main">
        <Card title={t("dash.chart")} subtitle={t("dash.chartSub")}>
          <GroupedBarChart data={data.chart} series={[{ key: "premiums", label: t("dash.premiums") }, { key: "claims", label: t("dash.claimsReceived") }]} />
        </Card>
        <Card title={t("dash.checklist")}>
          <CheckRow icon={Mail} label={t("dash.emailStatus")} ok={p.emailConfirmed} status={p.emailConfirmed ? "Verified" : "Pending"} to="/app/profile" />
          <CheckRow icon={ScanFace} label={t("dash.kycStatus")} ok={p.kycStatus === "Verified"} status={p.kycStatus} to="/app/identity" />
          <CheckRow icon={Landmark} label={t("dash.bankStatus")} ok={data.bankState === "Verified"} status={data.bankState} to="/app/bank-accounts" action={t("bank.add")} />
          <CheckRow icon={HeartHandshake} label={t("dash.nomineeStatus")} ok={data.nomineeCount > 0} status={data.nomineeCount > 0 ? "Active" : "None"} to="/app/nominees" action={t("nom.add")} />
        </Card>
      </div>

      <div className="grid grid-2">
        <Card title={t("dash.myPolicies")} actions={<Button size="sm" variant="ghost" to="/app/policies">{t("common.viewAll")}</Button>}>
          {data.policies.length === 0 ? (
            <div className="stack-sm"><p className="text-muted">{t("pol.emptyMsg")}</p><Button to="/app/plans" icon={ShieldPlus} style={{ alignSelf: "flex-start" }}>{t("nav.plans")}</Button></div>
          ) : (
            <div className="stack-sm">
              {data.policies.map((x) => (
                <Link key={x.id} to={`/app/policies/${x.id}`} className="verify-item" style={{ textDecoration: "none", color: "inherit" }}>
                  <TypeIcon icon={x.typeIcon} size={18} />
                  <div className="grow">
                    <div className="fw-600">{localized(x, "planName", lang)}</div>
                    <div className="text-xs text-muted">{x.policyNumber} · {formatMoney(x.coverageAmount)}{x.endDate ? ` · ${formatDate(x.endDate)}` : ""}</div>
                  </div>
                  <StatusBadge status={x.status} />
                </Link>
              ))}
            </div>
          )}
        </Card>
        <Card title={t("dash.upcoming")} actions={<Button size="sm" variant="ghost" to="/app/premiums">{t("common.viewAll")}</Button>}>
          <DataTable rows={data.upcomingPremiums} emptyIcon={CalendarClock} emptyTitle={t("dash.noUpcoming")} columns={[
            { key: "policyNumber", header: t("common.policy"), render: (r) => <span className="mono text-sm">{r.policyNumber}</span> },
            { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
            { key: "amountDue", header: t("pol.amountDue"), align: "right", render: (r) => formatMoney(r.amountDue) },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          ]} />
        </Card>
      </div>

      <Card title={t("dash.recentClaims")} actions={<Button size="sm" icon={ClipboardPlus} to="/app/claims/new">{t("clm.new")}</Button>}>
        <DataTable rows={data.recentClaims} emptyIcon={ClipboardCheck} emptyTitle={t("clm.empty")} columns={[
          { key: "claimNumber", header: t("clm.number"), render: (r) => <Link to={`/app/claims/${r.id}`} className="mono">{r.claimNumber}</Link> },
          { key: "category", header: t("clm.category") },
          { key: "claimAmount", header: t("clm.claimed"), align: "right", render: (r) => formatMoney(r.claimAmount) },
          { key: "approvedAmount", header: t("clm.approved"), align: "right", render: (r) => (r.approvedAmount != null ? formatMoney(r.approvedAmount) : "—") },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
        ]} />
      </Card>
    </div>
  );
}
