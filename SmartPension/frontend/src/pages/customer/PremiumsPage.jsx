import { useState } from "react";
import { Link } from "react-router-dom";
import { FileDown, Receipt, Wallet } from "lucide-react";
import { premiumApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, DataTable, Input, PageHeader, Pagination, StatusBadge, Tabs } from "../../components/ui";
import { PayPremiumModal } from "../../components/insurance/Widgets";

export default function PremiumsPage() {
  const { t, formatMoney, formatDate, formatDateTime } = useI18n();
  const toast = useToast();
  const [status, setStatus] = useState("open");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [paying, setPaying] = useState(null);
  const q = useDebounced(search);
  const pageSize = 15;
  const list = useApi(() => premiumApi.list({ status, search: q, page, pageSize }), [status, q, page]);
  const items = list.data?.items || [];
  // Only the earliest unpaid instalment of each policy can be paid.
  const payable = new Set(Object.values(items.filter((x) => x.status === "Pending" || x.status === "Overdue")
    .reduce((acc, x) => { if (!acc[x.policyId] || acc[x.policyId].installmentNumber > x.installmentNumber) acc[x.policyId] = x; return acc; }, {}))
    .map((x) => x.id));
  const overdue = items.filter((x) => x.status === "Overdue").length;
  const dl = (fn) => fn().catch((e) => toast.error(getErrorMessage(e)));

  const columns = [
    { key: "policyNumber", header: t("common.policy"), render: (r) => <><Link to={`/app/policies/${r.policyId}`} className="mono">{r.policyNumber}</Link><div className="text-xs text-muted">{r.planName}</div></> },
    { key: "installmentNumber", header: t("pol.inst"), render: (r) => `#${r.installmentNumber}` },
    { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
    { key: "amountDue", header: t("pol.amountDue"), align: "right", render: (r) => (
      <>{formatMoney(r.status === "Paid" ? r.amountPaid : r.amountDue)}{r.lateFee > 0 && <div className="text-xs text-muted">{t("prem.lateNote", { fee: formatMoney(r.lateFee) })}</div>}</>
    ) },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
    { key: "paidAt", header: t("prem.paidOn"), render: (r) => (r.paidAt ? <><div>{formatDateTime(r.paidAt)}</div><div className="text-xs text-muted">{t(`method.${r.method}`)} · <span className="mono">{r.transactionId}</span></div></> : "—") },
    { key: "actions", header: t("common.actions"), render: (r) => (
      <div className="row" style={{ gap: 6 }}>
        {payable.has(r.id) && <Button size="sm" icon={Wallet} onClick={() => setPaying(r)}>{t("prem.pay")}</Button>}
        {r.status === "Paid"
          ? <Button size="sm" variant="ghost" icon={Receipt} onClick={() => dl(() => premiumApi.receipt(r.id))}>{t("pol.receipt")}</Button>
          : r.status !== "Cancelled" && <Button size="sm" variant="ghost" icon={FileDown} onClick={() => dl(() => premiumApi.invoice(r.id))}>{t("pol.invoice")}</Button>}
      </div>
    ) },
  ];

  return (
    <div className="stack-lg">
      <PageHeader title={t("prem.title")} subtitle={t("prem.sub")} />
      {overdue > 0 && status === "open" && <Alert tone="danger">{t("prem.overdueBanner", { n: overdue })}</Alert>}
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={[
            { value: "open", label: t("prem.upcoming") }, { value: "Overdue", label: t("prem.overdueTab") },
            { value: "Paid", label: t("prem.paidTab") }, { value: "", label: t("prem.allTab") },
          ]} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable columns={columns} rows={items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Wallet} emptyTitle={t("prem.empty")} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <PayPremiumModal premium={paying} pay={premiumApi.pay} onClose={() => setPaying(null)} onPaid={() => list.reload()} />
    </div>
  );
}
