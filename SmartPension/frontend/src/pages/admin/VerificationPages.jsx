import { useState } from "react";
import { Link } from "react-router-dom";
import { Building2, CheckCircle2, Eye, HeartHandshake, History, MessageSquareReply, MessageSquareWarning, ScanFace, XCircle } from "lucide-react";
import { adminApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, Checkbox, ConfirmDialog, DataTable, Input, Modal, PageHeader, Pagination, ReasonDialog, Select, StatusBadge, Tabs, Textarea } from "../../components/ui";
import { Facts } from "../../components/insurance/Widgets";
import { BankHistoryModal } from "../customer/BankAccountsPage";
import { openBlob } from "../../lib/format";

function useOpen() {
  const toast = useToast();
  return (fn) => openBlob(fn).catch((e) => toast.error(getErrorMessage(e)));
}

export function IdentityReviewPage() {
  const { t, formatDate, formatDateTime } = useI18n();
  const open = useOpen();
  const [tab, setTab] = useState("kyc");
  const [status, setStatus] = useState("Pending");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [reviewing, setReviewing] = useState(null);
  const [nid, setNid] = useState(null);
  const [rejecting, setRejecting] = useState(null);
  const q = useDebounced(search);
  const pageSize = 20;
  const kyc = useApi(() => (tab === "kyc" ? adminApi.kyc({ status, search: q, page, pageSize }) : Promise.resolve(null)), [tab, status, q, page]);
  const faces = useApi(() => (tab === "faces" ? adminApi.faces({ status: status === "all" ? "" : status, search: q, page, pageSize }) : Promise.resolve(null)), [tab, status, q, page]);
  const { busy, run } = useAction();
  const done = () => { setReviewing(null); setRejecting(null); setNid(null); kyc.reload(); faces.reload(); };
  const list = tab === "kyc" ? kyc : faces;

  const startReview = async (r) => {
    setReviewing(r);
    setNid(null);
    try { setNid(await adminApi.customerNidNumber(r.customerId)); } catch { /* shown masked */ }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.identityReview")} subtitle={t("adm.identitySub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={tab} onChange={(v) => { setTab(v); setPage(1); }} tabs={[{ value: "kyc", label: t("adm.kycQueue") }, { value: "faces", label: t("adm.faceChecks") }]} />
          <Select aria-label={t("common.status")} value={status} onChange={(e) => { setStatus(e.target.value); setPage(1); }}
            options={["Pending", "Verified", "Rejected", ...(tab === "kyc" ? ["NotSubmitted"] : []), "all"].map((s) => ({ value: s, label: s === "all" ? t("common.all") : t(`status.${s}`) }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        {tab === "kyc" ? (
          <DataTable rows={kyc.data?.items} rowKey="customerId" loading={kyc.loading} error={kyc.error} onRetry={kyc.reload} emptyIcon={ScanFace} columns={[
            { key: "fullName", header: t("common.customer"), render: (r) => <><Link to={`/admin/customers/${r.customerId}`} className="fw-600">{r.fullName}</Link><div className="text-xs text-muted mono">{r.customerCode}</div></> },
            { key: "nidNumber", header: t("auth.nid"), render: (r) => <span className="mono">{r.nidNumber}</span> },
            { key: "dateOfBirth", header: t("auth.dob"), render: (r) => formatDate(r.dateOfBirth) },
            { key: "docs", header: t("kyc.docs"), render: (r) => `${r.hasNidFront ? "✓" : "–"} / ${r.hasNidBack ? "✓" : "–"} · ${r.faceEnrolled ? t("face.enrolledCol") : t("face.notEnrolled")}` },
            { key: "kycSubmittedAt", header: t("status.Submitted"), render: (r) => formatDateTime(r.kycSubmittedAt) },
            { key: "kycStatus", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.kycStatus} />}{r.kycNote && <div className="text-xs text-muted">{r.kycNote}</div>}</> },
            { key: "actions", header: t("common.actions"), render: (r) => r.hasNidFront && <Button size="sm" variant="secondary" onClick={() => startReview(r)}>{t("common.view")}</Button> },
          ]} />
        ) : (
          <DataTable rows={faces.data?.items} loading={faces.loading} error={faces.error} onRetry={faces.reload} emptyIcon={ScanFace} columns={[
            { key: "customerName", header: t("common.customer"), render: (r) => <><Link to={`/admin/customers/${r.customerId}`}>{r.customerName}</Link><div className="text-xs text-muted mono">{r.customerCode}</div></> },
            { key: "purpose", header: t("common.type"), render: (r) => <StatusBadge status={r.purpose} /> },
            { key: "method", header: t("face.methodCol"), render: (r) => t(`face.method.${r.method}`) },
            { key: "matchDistance", header: t("face.distanceCol"), align: "right", render: (r) => (r.matchDistance != null ? r.matchDistance.toFixed(3) : "—") },
            { key: "livenessPassed", header: "Liveness", render: (r) => (r.livenessPassed == null ? "—" : r.livenessPassed ? t("common.yes") : t("common.no")) },
            { key: "submittedAt", header: t("common.date"), render: (r) => formatDateTime(r.submittedAt) },
            { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.rejectionReason && <div className="text-xs text-muted">{r.rejectionReason}</div>}</> },
            { key: "actions", header: t("common.actions"), render: (r) => (
              <div className="row" style={{ gap: 6 }}>
                <Button size="sm" variant="ghost" icon={Eye} onClick={() => open(() => adminApi.facePhotoUrl(r.id))}>{t("adm.facePhoto")}</Button>
                {r.status !== "Verified" && <Button size="sm" variant="ghost" icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.approveFace(r.id), { onSuccess: done })}>{t("adm.approve")}</Button>}
                {r.status !== "Rejected" && <Button size="sm" variant="ghost" icon={XCircle} onClick={() => setRejecting({ kind: "face", id: r.id })}>{t("adm.reject")}</Button>}
              </div>
            ) },
          ]} />
        )}
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>

      <Modal open={!!reviewing} onClose={() => setReviewing(null)} title={reviewing?.fullName} size="lg" closeDisabled={busy}
        footer={reviewing && reviewing.kycStatus !== "Verified" && <>
          <Button variant="outline" icon={XCircle} onClick={() => setRejecting({ kind: "kyc", id: reviewing.customerId })}>{t("adm.kycReject")}</Button>
          <Button icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.verifyKyc(reviewing.customerId), { onSuccess: done })}>{t("adm.kycVerify")}</Button>
        </>}>
        {reviewing && (
          <div className="stack">
            <Alert tone="info">{t("adm.compareHint")}</Alert>
            <Facts items={[
              [t("common.code"), reviewing.customerCode], [t("common.name"), nid?.fullName || reviewing.fullName],
              [t("auth.nid"), <span key="n" className="mono">{nid?.nidNumber || reviewing.nidNumber}</span>], [t("auth.dob"), formatDate(nid?.dateOfBirth || reviewing.dateOfBirth)],
              [t("common.phone"), reviewing.phone], [t("common.email"), reviewing.email],
            ]} />
            <div className="row" style={{ flexWrap: "wrap" }}>
              {reviewing.hasNidFront && <Button variant="outline" icon={Eye} onClick={() => open(() => adminApi.customerNidUrl(reviewing.customerId, "front"))}>{t("kyc.viewFront")}</Button>}
              {reviewing.hasNidBack && <Button variant="outline" icon={Eye} onClick={() => open(() => adminApi.customerNidUrl(reviewing.customerId, "back"))}>{t("kyc.viewBack")}</Button>}
              {reviewing.faceEnrolled && <Button variant="outline" icon={ScanFace} onClick={() => open(() => adminApi.customerNidUrl(reviewing.customerId, "face"))}>{t("adm.enrolledFace")}</Button>}
            </div>
          </div>
        )}
      </Modal>
      <ReasonDialog open={!!rejecting} title={t("adm.reject")} loading={busy} onCancel={() => setRejecting(null)}
        onConfirm={(reason) => run(() => (rejecting.kind === "kyc" ? adminApi.rejectKyc(rejecting.id, reason) : adminApi.rejectFace(rejecting.id, reason)), { onSuccess: done })} />
    </div>
  );
}

export function BankVerificationsPage() {
  const { t, formatDate } = useI18n();
  const toast = useToast();
  const [status, setStatus] = useState("Pending");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [verifying, setVerifying] = useState(null);
  const [rejecting, setRejecting] = useState(null);
  const [historyOf, setHistoryOf] = useState(null);
  const [revealed, setRevealed] = useState({});
  const q = useDebounced(search);
  const pageSize = 15;
  const list = useApi(() => adminApi.bankAccounts({ page, pageSize, status, search: q }), [page, status, q]);
  const { busy, run } = useAction();
  const done = () => { setVerifying(null); setRejecting(null); list.reload(); };
  const reveal = async (id) => {
    try { const r = await adminApi.revealBank(id); setRevealed((x) => ({ ...x, [id]: r.accountNumber })); } catch (e) { toast.error(getErrorMessage(e)); }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.bankVerification")} subtitle={t("adm.bankSub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["Pending", "Verified", "Rejected", ""].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Building2} columns={[
          { key: "customerName", header: t("common.customer"), render: (r) => <><Link to={`/admin/customers/${r.customerId}`} className="fw-600">{r.customerName}</Link><div className="text-xs text-muted mono">{r.customerCode}</div></> },
          { key: "bank", header: t("bank.bankName"), render: (r) => <><div>{r.bankName}</div><div className="text-xs text-muted">{r.branchName}</div></> },
          { key: "accountHolderName", header: t("bank.holder") },
          { key: "accountNumber", header: t("adm.accountNumber"), render: (r) => (
            <span className="mono">{revealed[r.id] || r.accountNumber} {!revealed[r.id] && <Button size="sm" variant="ghost" icon={Eye} onClick={() => reveal(r.id)}>{t("common.reveal")}</Button>}</span>
          ) },
          { key: "routingNumber", header: t("bank.routing"), render: (r) => <span className="mono">{r.routingNumber || "—"}</span> },
          { key: "updatedAt", header: t("common.updated"), render: (r) => formatDate(r.updatedAt) },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.rejectionReason && <div className="text-xs text-muted">{r.rejectionReason}</div>}</> },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              {r.status !== "Verified" && <Button size="sm" variant="secondary" icon={CheckCircle2} onClick={() => setVerifying(r)}>{t("adm.verify")}</Button>}
              {r.status !== "Rejected" && <Button size="sm" variant="outline" icon={XCircle} onClick={() => setRejecting(r)}>{t("adm.reject")}</Button>}
              <Button size="sm" variant="ghost" icon={History} onClick={() => setHistoryOf(r.id)}>{t("common.history")}</Button>
            </div>
          ) },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <ConfirmDialog open={!!verifying} title={t("adm.verify")} tone="secondary" confirmLabel={t("adm.verify")} loading={busy}
        message={verifying && `${verifying.customerName} — ${verifying.bankName} ${verifying.accountNumber}`}
        onCancel={() => setVerifying(null)} onConfirm={() => run(() => adminApi.verifyBank(verifying.id), { onSuccess: done })} />
      <ReasonDialog open={!!rejecting} title={t("adm.reject")} loading={busy} message={rejecting && `${rejecting.customerName} — ${rejecting.bankName}`}
        onCancel={() => setRejecting(null)} onConfirm={(reason) => run(() => adminApi.rejectBank(rejecting.id, reason), { onSuccess: done })} />
      <BankHistoryModal accountId={historyOf} onClose={() => setHistoryOf(null)} load={adminApi.bankHistory} />
    </div>
  );
}

export function AdminNomineesPage() {
  const { t, formatDate, formatNumber } = useI18n();
  const open = useOpen();
  const [status, setStatus] = useState("Pending");
  const [includeDeleted, setIncludeDeleted] = useState(false);
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [rejecting, setRejecting] = useState(null);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.nominees({ status, search: q, page, pageSize, includeDeleted }), [status, q, page, includeDeleted]);
  const { busy, run } = useAction();
  const done = () => { setRejecting(null); list.reload(); };
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.nominees")} subtitle={t("adm.nomineesSub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["Pending", "Verified", "Rejected", ""].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Checkbox label={t("adm.includeRemoved")} checked={includeDeleted} onChange={setIncludeDeleted} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={HeartHandshake} columns={[
          { key: "customerName", header: t("common.customer"), render: (r) => <><Link to={`/admin/customers/${r.customerId}`}>{r.customerName}</Link><div className="text-xs text-muted mono">{r.customerCode}</div></> },
          { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted">{r.relationship}</div></> },
          { key: "sharePercentage", header: t("nom.share"), align: "right", render: (r) => `${formatNumber(r.sharePercentage)}%` },
          { key: "nidNumber", header: t("nom.nid"), render: (r) => <span className="mono">{r.nidNumber || "—"}</span> },
          { key: "dateOfBirth", header: t("nom.dob"), render: (r) => formatDate(r.dateOfBirth) },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.isDeleted ? "Cancelled" : r.status} />}{r.reviewNote && <div className="text-xs text-muted">{r.reviewNote}</div>}</> },
          { key: "actions", header: t("common.actions"), render: (r) => !r.isDeleted && (
            <div className="row" style={{ gap: 6 }}>
              {r.hasDocument && <Button size="sm" variant="ghost" icon={Eye} onClick={() => open(() => adminApi.nomineeDocumentUrl(r.id))}>{t("nom.document")}</Button>}
              {r.status !== "Verified" && <Button size="sm" variant="secondary" icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.verifyNominee(r.id), { onSuccess: done })}>{t("adm.verify")}</Button>}
              {r.status !== "Rejected" && <Button size="sm" variant="outline" icon={XCircle} onClick={() => setRejecting(r)}>{t("adm.reject")}</Button>}
            </div>
          ) },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <ReasonDialog open={!!rejecting} title={t("adm.reject")} loading={busy} message={rejecting && `${rejecting.fullName} — ${rejecting.customerName}`}
        onCancel={() => setRejecting(null)} onConfirm={(reason) => run(() => adminApi.rejectNominee(rejecting.id, reason), { onSuccess: done })} />
    </div>
  );
}

export function ComplaintsPage() {
  const { t, formatDateTime } = useI18n();
  const [status, setStatus] = useState("Open");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [responding, setResponding] = useState(null);
  const [form, setForm] = useState({ response: "", status: "Resolved" });
  const q = useDebounced(search);
  const pageSize = 15;
  const list = useApi(() => adminApi.complaints({ status, search: q, page, pageSize }), [status, q, page]);
  const { busy, run } = useAction();
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.complaints")} subtitle={t("adm.complaintsSub")} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["Open", "InProgress", "Resolved", "Closed", ""].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={MessageSquareWarning} columns={[
          { key: "complaintNumber", header: t("sup.number"), render: (r) => <span className="mono text-sm">{r.complaintNumber}</span> },
          { key: "customerName", header: t("common.customer"), render: (r) => <><div>{r.customerName}</div><div className="text-xs text-muted mono">{r.customerCode}</div></> },
          { key: "subject", header: t("sup.subject"), render: (r) => <><div className="fw-600">{r.subject}</div><div className="text-xs text-muted">{t(`sup.cat.${r.category}`)}</div><div className="text-sm" style={{ maxWidth: 420 }}>{r.message}</div></> },
          { key: "createdAt", header: t("common.date"), render: (r) => formatDateTime(r.createdAt) },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.adminResponse && <div className="text-xs text-muted" style={{ maxWidth: 260 }}>{r.adminResponse}</div>}</> },
          { key: "actions", header: t("common.actions"), render: (r) => <Button size="sm" variant="secondary" icon={MessageSquareReply}
            onClick={() => { setForm({ response: r.adminResponse || "", status: r.status === "Open" ? "InProgress" : r.status }); setResponding(r); }}>{t("adm.respond")}</Button> },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <Modal open={!!responding} onClose={() => setResponding(null)} title={t("adm.respond")} closeDisabled={busy}
        footer={<><Button variant="outline" onClick={() => setResponding(null)} disabled={busy}>{t("common.cancel")}</Button>
          <Button loading={busy} disabled={form.response.trim().length < 2} onClick={() => run(() => adminApi.respondComplaint(responding.id, form), { onSuccess: () => { setResponding(null); list.reload(); } })}>{t("common.save")}</Button></>}>
        {responding && (
          <div className="stack">
            <Alert tone="info" title={responding.subject}>{responding.message}</Alert>
            <Select label={t("common.status")} value={form.status} onChange={(e) => setForm((f) => ({ ...f, status: e.target.value }))}
              options={["Open", "InProgress", "Resolved", "Closed"].map((s) => ({ value: s, label: t(`status.${s}`) }))} />
            <Textarea label={t("adm.response")} rows={4} value={form.response} onChange={(e) => setForm((f) => ({ ...f, response: e.target.value }))} />
          </div>
        )}
      </Modal>
    </div>
  );
}
