import { useState } from "react";
import { Link, useNavigate } from "react-router-dom";
import { CheckCircle2, ClipboardCheck, Receipt, RotateCcw, XCircle } from "lucide-react";
import { adminApi } from "../../api/services";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { Button, Card, DataTable, Input, Modal, PageHeader, Pagination, ReasonDialog, Select, StatusBadge, Tabs } from "../../components/ui";

export function AdminClaimsPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const navigate = useNavigate();
  const [status, setStatus] = useState("open");
  const [officerId, setOfficerId] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.claims({ status, officerId, search: q, page, pageSize }), [status, officerId, q, page]);
  const officers = useApi(() => adminApi.officers(), []);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.adminClaims")} subtitle={t("adm.claimsSub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["open", "Recommended", "Submitted", "UnderReview", "Approved", "Paid", "Rejected", "Withdrawn", ""]
            .map((s) => ({ value: s, label: s === "open" ? t("common.open") : s ? t(`status.${s}`) : t("common.all") }))} />
          <Select aria-label={t("common.officer")} value={officerId} onChange={(e) => { setOfficerId(e.target.value); setPage(1); }} placeholder={`${t("common.officer")}: ${t("common.all")}`}
            options={(officers.data || []).map((o) => ({ value: String(o.id), label: o.fullName }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={ClipboardCheck}
          onRowClick={(r) => navigate(`/admin/claims/${r.id}`)} columns={[
            { key: "claimNumber", header: t("clm.number"), render: (r) => <span className="mono">{r.claimNumber}</span> },
            { key: "customerName", header: t("common.customer"), render: (r) => <><div>{r.customerName}</div><div className="text-xs text-muted">{r.policyNumber} · {r.typeCode}</div></> },
            { key: "category", header: t("clm.category") },
            { key: "claimAmount", header: t("clm.claimed"), align: "right", render: (r) => formatMoney(r.claimAmount) },
            { key: "approvedAmount", header: t("clm.approved"), align: "right", render: (r) => (r.approvedAmount != null ? formatMoney(r.approvedAmount) : r.recommendedAmount != null ? <span className="text-muted">{formatMoney(r.recommendedAmount)}</span> : "—") },
            { key: "assignedOfficerName", header: t("common.officer"), render: (r) => r.assignedOfficerName || "—" },
            { key: "submittedAt", header: t("status.Submitted"), render: (r) => formatDate(r.submittedAt) },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
    </div>
  );
}

export function ClaimPaymentsPage() {
  const { t, formatMoney, formatDateTime } = useI18n();
  const [status, setStatus] = useState("Pending");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [paying, setPaying] = useState(null);
  const [reference, setReference] = useState("");
  const [failing, setFailing] = useState(null);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.claimPayments({ status, search: q, page, pageSize }), [status, q, page]);
  const { busy, run } = useAction();
  const done = () => { setPaying(null); setFailing(null); list.reload(); };
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.claimPayments")} subtitle={t("adm.payoutsSub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["Pending", "Paid", "Failed", ""].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Receipt} columns={[
          { key: "claimNumber", header: t("clm.number"), render: (r) => <Link to={`/admin/claims/${r.claimId}`} className="mono">{r.claimNumber}</Link> },
          { key: "customerName", header: t("common.customer"), render: (r) => <><div>{r.customerName}</div><div className="text-xs text-muted mono">{r.customerCode}</div></> },
          { key: "bank", header: t("clm.payoutAccount"), render: (r) => <><div>{r.bankName}</div><div className="text-xs mono">{r.accountNumber}</div></> },
          { key: "amount", header: t("common.amount"), align: "right", render: (r) => <strong>{formatMoney(r.amount)}</strong> },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.failureReason && <div className="text-xs text-muted">{r.failureReason}</div>}</> },
          { key: "reference", header: t("common.reference"), render: (r) => <span className="mono text-xs">{r.reference || "—"}</span> },
          { key: "dates", header: t("common.date"), render: (r) => formatDateTime(r.paidAt || r.createdAt) },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              {r.status === "Pending" && <>
                <Button size="sm" icon={CheckCircle2} onClick={() => { setReference(""); setPaying(r); }}>{t("adm.markPaid")}</Button>
                <Button size="sm" variant="ghost" icon={XCircle} onClick={() => setFailing(r)}>{t("adm.markFailed")}</Button>
              </>}
              {r.status === "Failed" && <Button size="sm" variant="outline" icon={RotateCcw} loading={busy} onClick={() => run(() => adminApi.retryClaimPayment(r.id), { onSuccess: done })}>{t("adm.retry")}</Button>}
            </div>
          ) },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <Modal open={!!paying} onClose={() => setPaying(null)} title={t("adm.markPaid")} closeDisabled={busy}
        footer={<><Button variant="outline" onClick={() => setPaying(null)} disabled={busy}>{t("common.cancel")}</Button>
          <Button loading={busy} disabled={reference.trim().length < 4} onClick={() => run(() => adminApi.markClaimPaid(paying.id, reference.trim()), { onSuccess: done })}>{t("adm.markPaid")}</Button></>}>
        {paying && (
          <div className="stack">
            <p className="text-muted">{paying.claimNumber} — {paying.customerName} · {paying.bankName} {paying.accountNumber} · <strong>{formatMoney(paying.amount)}</strong></p>
            <Input label={t("adm.payoutRef")} required value={reference} onChange={(e) => setReference(e.target.value)} autoFocus />
          </div>
        )}
      </Modal>
      <ReasonDialog open={!!failing} title={t("adm.markFailed")} confirmLabel={t("adm.markFailed")} loading={busy}
        onCancel={() => setFailing(null)} onConfirm={(reason) => run(() => adminApi.failClaimPayment(failing.id, reason), { onSuccess: done })} />
    </div>
  );
}
