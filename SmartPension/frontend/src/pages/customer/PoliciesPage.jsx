import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { FileStack, ShieldPlus } from "lucide-react";
import { policyApi } from "../../api/services";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { Button, Card, DataTable, PageHeader, StatusBadge, Tabs } from "../../components/ui";
import { TypeIcon } from "../../components/insurance/Widgets";
import { localized } from "../../lib/format";

export default function PoliciesPage() {
  const { t, lang, formatMoney, formatDate } = useI18n();
  const navigate = useNavigate();
  const [status, setStatus] = useState("");
  const list = useApi(() => policyApi.list(status), [status]);

  const columns = [
    { key: "plan", header: t("common.plan"), render: (r) => (
      <div className="row" style={{ gap: 10 }}>
        <TypeIcon icon={r.typeIcon} size={16} />
        <div><div className="fw-600">{localized(r, "planName", lang)}</div><div className="text-xs text-muted mono">{r.policyNumber}</div></div>
      </div>
    ) },
    { key: "coverageAmount", header: t("plan.coverage"), align: "right", sortable: true, render: (r) => formatMoney(r.coverageAmount) },
    { key: "installmentAmount", header: t("pol.premium"), align: "right", render: (r) => <>{formatMoney(r.installmentAmount)}<div className="text-xs text-muted">{t(`freq.${r.paymentFrequency}`)}</div></> },
    { key: "period", header: t("pol.period"), render: (r) => (r.startDate ? `${formatDate(r.startDate)} – ${formatDate(r.endDate)}` : t("pol.appliedOn", { date: formatDate(r.appliedAt) })) },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
  ];

  return (
    <div className="stack-lg">
      <PageHeader title={t("pol.title")} subtitle={t("pol.sub")} actions={<Button to="/app/plans" icon={ShieldPlus}>{t("nav.plans")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={setStatus} tabs={["", "Active", "Pending", "Approved", "Lapsed", "Expired", "Cancelled", "Rejected"]
            .map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
        </div>
        <DataTable columns={columns} rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload}
          onRowClick={(r) => navigate(`/app/policies/${r.id}`)} emptyIcon={FileStack} emptyTitle={t("pol.empty")} emptyMessage={t("pol.emptyMsg")} />
      </Card>
    </div>
  );
}
