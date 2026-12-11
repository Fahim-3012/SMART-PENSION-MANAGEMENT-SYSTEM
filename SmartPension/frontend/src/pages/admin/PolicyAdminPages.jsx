import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { Banknote, CheckCircle2, FileDown, FileStack, PlayCircle, Receipt, XCircle } from "lucide-react";
import { adminApi, catalogApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, DataTable, Input, Modal, PageHeader, Pagination, ReasonDialog, Select, StatusBadge, Tabs, Textarea } from "../../components/ui";
import { RecordPaymentModal } from "../shared/PolicyDetailPage";
import { localized, toInputDate } from "../../lib/format";

/** Policy list. With `applications` it opens on pending applications with quick approve / reject. */
export function AdminPoliciesPage({ applications = false }) {
  const { t, lang, formatMoney, formatDate } = useI18n();
  const navigate = useNavigate();
  const [status, setStatus] = useState(applications ? "Pending" : "");
  const [type, setType] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [approving, setApproving] = useState(null);
  const [rejecting, setRejecting] = useState(null);
  const [approve, setApprove] = useState({ startDate: toInputDate(new Date()), note: "" });
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.policies({ status, type, search: q, page, pageSize, sortDesc: !applications }), [status, type, q, page, applications]);
  const types = useApi(() => catalogApi.types(), []);
  const { busy, run } = useAction();
  const done = () => { setApproving(null); setRejecting(null); list.reload(); };

  const columns = [
    { key: "policyNumber", header: t("pol.number"), render: (r) => <span className="mono">{r.policyNumber}</span> },
    { key: "customerName", header: t("common.customer"), render: (r) => <><div>{r.customerName}</div><div className="text-xs text-muted mono">{r.customerCode}</div></> },
    { key: "planName", header: t("common.plan"), render: (r) => <><div>{localized(r, "planName", lang)}</div><div className="text-xs text-muted">{r.typeName}</div></> },
    { key: "coverageAmount", header: t("plan.coverage"), align: "right", render: (r) => formatMoney(r.coverageAmount) },
    { key: "premium", header: t("pol.premium"), align: "right", render: (r) => <>{formatMoney(r.installmentAmount)}<div className="text-xs text-muted">{t(`freq.${r.paymentFrequency}`)}</div></> },
    { key: "dates", header: applications ? t("common.date") : t("pol.period"), render: (r) => (applications || !r.startDate ? formatDate(r.appliedAt) : `${formatDate(r.startDate)} – ${formatDate(r.endDate)}`) },
    { key: "agentName", header: t("common.agent"), render: (r) => r.agentName || "—" },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
    ...(status === "Pending" ? [{ key: "actions", header: t("common.actions"), render: (r) => (
      <div className="row" style={{ gap: 6 }} onClick={(e) => e.stopPropagation()} onKeyDown={(e) => e.stopPropagation()}>
        <Button size="sm" icon={CheckCircle2} onClick={() => { setApprove({ startDate: toInputDate(new Date()), note: "" }); setApproving(r); }}>{t("adm.approve")}</Button>
        <Button size="sm" variant="outline" icon={XCircle} onClick={() => setRejecting(r)}>{t("adm.reject")}</Button>
      </div>
    ) }] : []),
  ];

  return (
    <div className="stack-lg">
      <PageHeader title={applications ? t("nav.applications") : t("nav.policies")} subtitle={applications ? t("adm.applicationsSub") : t("adm.policiesSub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={(applications ? ["Pending", "Approved", "Rejected"] : ["", "Pending", "Approved", "Active", "renewal", "Lapsed", "Expired", "Cancelled", "Rejected"])
            .map((s) => ({ value: s, label: s === "renewal" ? t("agt.renewals") : s ? t(`status.${s}`) : t("common.all") }))} />
          <Select aria-label={t("common.type")} value={type} onChange={(e) => { setType(e.target.value); setPage(1); }} placeholder={t("plan.allTypes")}
            options={(types.data || []).map((x) => ({ value: x.code, label: localized(x, "name", lang) }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} columns={columns} emptyIcon={FileStack}
          onRowClick={(r) => navigate(`/admin/policies/${r.id}`)} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <Modal open={!!approving} onClose={() => setApproving(null)} title={t("adm.approveTitle")} closeDisabled={busy}
        footer={<><Button variant="outline" onClick={() => setApproving(null)} disabled={busy}>{t("common.cancel")}</Button>
          <Button icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.approvePolicy(approving.id, approve), { onSuccess: done })}>{t("adm.approve")}</Button></>}>
        {approving && (
          <div className="stack">
            <p className="text-muted">{approving.policyNumber} — {approving.customerName} · {approving.planName} · {formatMoney(approving.coverageAmount)}</p>
            <Input label={t("adm.startDate")} type="date" value={approve.startDate} onChange={(e) => setApprove((a) => ({ ...a, startDate: e.target.value }))} />
            <Textarea label={t("adm.approveNote")} rows={2} value={approve.note} onChange={(e) => setApprove((a) => ({ ...a, note: e.target.value }))} />
            <Link to={`/admin/policies/${approving.id}`}>{t("common.details")}</Link>
          </div>
        )}
      </Modal>
      <ReasonDialog open={!!rejecting} title={t("adm.reject")} message={rejecting && `${rejecting.policyNumber} — ${rejecting.customerName}`} loading={busy}
        onCancel={() => setRejecting(null)} onConfirm={(reason) => run(() => adminApi.rejectPolicy(rejecting.id, reason), { onSuccess: done })} />
    </div>
  );
}

export function AdminPremiumsPage() {
  const { t, formatMoney, formatDate, formatDateTime } = useI18n();
  const toast = useToast();
  const [status, setStatus] = useState("Overdue");
  const [search, setSearch] = useState("");
  const [range, setRange] = useState({ from: "", to: "" });
  const [page, setPage] = useState(1);
  const [recording, setRecording] = useState(null);
  const [waiving, setWaiving] = useState(null);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.premiums({ status, search: q, page, pageSize, ...range }), [status, q, page, range]);
  const { busy, run } = useAction();
  const dl = (fn) => fn().catch((e) => toast.error(getErrorMessage(e)));

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.adminPremiums")} subtitle={t("adm.premiumsSub")}
        actions={<Button variant="outline" icon={PlayCircle} loading={busy} onClick={() => run(() => adminApi.runMaintenance(), { onSuccess: list.reload })}>{t("adm.runMaintenance")}</Button>} />
      <Alert tone="info">{t("adm.maintenanceHint")}</Alert>
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={[
            { value: "Overdue", label: t("prem.overdueTab") }, { value: "open", label: t("prem.upcoming") }, { value: "Paid", label: t("prem.paidTab") }, { value: "", label: t("prem.allTab") },
          ]} />
          <Input type="date" aria-label={t("common.from")} value={range.from} onChange={(e) => { setRange((r) => ({ ...r, from: e.target.value })); setPage(1); }} />
          <Input type="date" aria-label={t("common.to")} value={range.to} onChange={(e) => { setRange((r) => ({ ...r, to: e.target.value })); setPage(1); }} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Banknote} emptyTitle={t("prem.empty")} columns={[
          { key: "policyNumber", header: t("common.policy"), render: (r) => <><Link to={`/admin/policies/${r.policyId}`} className="mono">{r.policyNumber}</Link><div className="text-xs text-muted">{r.customerName}</div></> },
          { key: "installmentNumber", header: t("pol.inst"), render: (r) => `#${r.installmentNumber}` },
          { key: "invoiceNumber", header: t("pol.invoice"), render: (r) => <span className="mono text-xs">{r.invoiceNumber}</span> },
          { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
          { key: "amountDue", header: t("pol.amountDue"), align: "right", render: (r) => <>{formatMoney(r.status === "Paid" ? r.amountPaid : r.amountDue)}{r.lateFee > 0 && <div className="text-xs text-muted">{t("pol.lateFee")}: {formatMoney(r.lateFee)}</div>}</> },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          { key: "paidAt", header: t("prem.paidOn"), render: (r) => (r.paidAt ? <><div>{formatDateTime(r.paidAt)}</div><div className="text-xs text-muted">{r.method && t(`method.${r.method}`)} · {r.receiptNumber}</div></> : "—") },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              {(r.status === "Pending" || r.status === "Overdue") && <>
                <Button size="sm" variant="secondary" onClick={() => setRecording(r)}>{t("adm.recordPayment")}</Button>
                {r.lateFee > 0 && <Button size="sm" variant="ghost" onClick={() => setWaiving(r)}>{t("adm.waiveLateFee")}</Button>}
              </>}
              {r.status === "Paid"
                ? <Button size="sm" variant="ghost" icon={Receipt} onClick={() => dl(() => adminApi.premiumReceipt(r.id))}>{t("pol.receipt")}</Button>
                : r.status !== "Cancelled" && <Button size="sm" variant="ghost" icon={FileDown} onClick={() => dl(() => adminApi.premiumInvoice(r.id))}>{t("pol.invoice")}</Button>}
            </div>
          ) },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <RecordPaymentModal premium={recording} onClose={() => setRecording(null)} onDone={list.reload} />
      <ReasonDialog open={!!waiving} title={t("adm.waiveLateFee")} confirmLabel={t("adm.waiveLateFee")} loading={busy}
        message={waiving && `${waiving.policyNumber} #${waiving.installmentNumber} — ${formatMoney(waiving.lateFee)}`}
        onCancel={() => setWaiving(null)} onConfirm={(reason) => run(() => adminApi.waiveLateFee(waiving.id, reason), { onSuccess: () => { setWaiving(null); list.reload(); } })} />
    </div>
  );
}
