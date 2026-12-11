import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import {
  Ban, CalendarCheck, CheckCircle2, ClipboardPlus, FileDown, Receipt, RefreshCcw, ShieldCheck, UserCog, Wallet, XCircle,
} from "lucide-react";
import { adminApi, agentApi, officerApi, policyApi, premiumApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import {
  Alert, Button, Card, ConfirmDialog, DataTable, ErrorState, Input, Modal, PageHeader, ReasonDialog, Select, Skeleton, StatCard,
  StatusBadge, Tabs, Textarea,
} from "../../components/ui";
import { DocumentList, DocumentUpload, Facts, PayPremiumModal, TypeIcon } from "../../components/insurance/Widgets";
import { PlanDetails } from "./PlansCatalog";
import { localized, PAYMENT_METHODS, POLICY_DOC_TYPES, toInputDate } from "../../lib/format";

const loaders = { customer: policyApi.get, agent: agentApi.policy, officer: officerApi.policy, admin: adminApi.policy };
const bases = { customer: "/app", agent: "/agent", officer: "/officer", admin: "/admin" };

/** Record an office / bank payment for one instalment (admin). */
export function RecordPaymentModal({ premium, onClose, onDone }) {
  const { t, formatMoney } = useI18n();
  const { busy, run } = useAction();
  const [form, setForm] = useState({ method: "Cash", transactionId: "", note: "" });
  return (
    <Modal open={!!premium} onClose={onClose} title={t("adm.recordPayment")} closeDisabled={busy}
      footer={<>
        <Button variant="outline" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
        <Button loading={busy} onClick={() => run(() => adminApi.recordPayment(premium.id, form), { onSuccess: () => { onClose(); onDone(); } })}>{t("adm.recordPayment")}</Button>
      </>}>
      {premium && (
        <div className="stack">
          <p className="text-muted">{premium.policyNumber} · {t("pol.inst")} {premium.installmentNumber} · <strong>{formatMoney(premium.amountDue)}</strong></p>
          <Select label={t("prem.method")} value={form.method} onChange={(e) => setForm((f) => ({ ...f, method: e.target.value }))}
            options={PAYMENT_METHODS.map((m) => ({ value: m, label: t(`method.${m}`) }))} />
          <Input label={t("prem.transaction")} value={form.transactionId} onChange={(e) => setForm((f) => ({ ...f, transactionId: e.target.value }))} hint={t("common.optional")} />
          <Textarea label={t("common.note")} rows={2} value={form.note} onChange={(e) => setForm((f) => ({ ...f, note: e.target.value }))} />
        </div>
      )}
    </Modal>
  );
}

export default function PolicyDetailPage({ mode = "customer" }) {
  const { id } = useParams();
  const { t, lang, formatMoney, formatDate, formatDateTime } = useI18n();
  const toast = useToast();
  const base = bases[mode];
  const policy = useApi(() => loaders[mode](id), [id, mode]);
  const agents = useApi(() => (mode === "admin" ? adminApi.agents({ status: "Active" }) : Promise.resolve([])), [mode]);
  const { busy, run } = useAction();
  const [tab, setTab] = useState("overview");
  const [paying, setPaying] = useState(null);
  const [recording, setRecording] = useState(null);
  const [dialog, setDialog] = useState(null); // renew | cancel | approve | reject | adminCancel | agent
  const [approve, setApprove] = useState({ startDate: toInputDate(new Date()), note: "" });
  const [agentId, setAgentId] = useState("");
  const [downloading, setDownloading] = useState(false);

  if (policy.error) return <Card><ErrorState error={policy.error} onRetry={policy.reload} /></Card>;
  if (!policy.data) return <Skeleton height={480} radius={18} />;
  const d = policy.data;
  const p = d.policy;
  const s = d.stats;
  const done = () => { setDialog(null); policy.reload(); };

  const download = async () => {
    setDownloading(true);
    try { await (mode === "admin" ? adminApi.policyCertificate(id) : policyApi.certificate(id)); }
    catch (e) { toast.error(getErrorMessage(e)); }
    finally { setDownloading(false); }
  };
  const docUrl = (docId) => (mode === "admin" ? adminApi.policyDocumentUrl(id, docId) : policyApi.documentUrl(id, docId));
  const canDownload = ["Approved", "Active", "Lapsed", "Expired"].includes(p.status) && (mode === "customer" || mode === "admin");
  const nextOpen = d.premiums.find((x) => x.status === "Pending" || x.status === "Overdue");

  const premiumCols = [
    { key: "installmentNumber", header: "#", width: 50 },
    { key: "invoiceNumber", header: t("pol.invoice"), render: (r) => <span className="mono text-sm">{r.invoiceNumber}</span> },
    { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
    { key: "amount", header: t("common.amount"), align: "right", render: (r) => formatMoney(r.amount) },
    { key: "lateFee", header: t("pol.lateFee"), align: "right", render: (r) => (r.lateFee ? formatMoney(r.lateFee) : "—") },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
    { key: "paidAt", header: t("prem.paidOn"), render: (r) => (r.paidAt ? <><div>{formatDate(r.paidAt)}</div><div className="text-xs text-muted">{r.method && t(`method.${r.method}`)}</div></> : "—") },
    { key: "actions", header: t("common.actions"), render: (r) => (
      <div className="row" style={{ gap: 6 }}>
        {mode === "customer" && d.actions.canPay && nextOpen?.id === r.id && <Button size="sm" icon={Wallet} onClick={() => setPaying(r)}>{t("prem.pay")}</Button>}
        {mode === "admin" && (r.status === "Pending" || r.status === "Overdue") && ["Approved", "Active", "Lapsed"].includes(p.status) &&
          <Button size="sm" variant="secondary" onClick={() => setRecording(r)}>{t("adm.recordPayment")}</Button>}
        {(mode === "customer" || mode === "admin") && r.status === "Paid" && (
          <Button size="sm" variant="ghost" icon={Receipt} onClick={() => (mode === "admin" ? adminApi.premiumReceipt(r.id) : premiumApi.receipt(r.id)).catch((e) => toast.error(getErrorMessage(e)))}>{t("pol.receipt")}</Button>
        )}
        {(mode === "customer" || mode === "admin") && r.status !== "Paid" && r.status !== "Cancelled" && (
          <Button size="sm" variant="ghost" icon={FileDown} onClick={() => (mode === "admin" ? adminApi.premiumInvoice(r.id) : premiumApi.invoice(r.id)).catch((e) => toast.error(getErrorMessage(e)))}>{t("pol.invoice")}</Button>
        )}
      </div>
    ) },
  ];
  const claimBase = mode === "customer" ? "/app/claims" : mode === "admin" ? "/admin/claims" : mode === "officer" ? "/officer/claims" : null;
  const claimCols = [
    { key: "claimNumber", header: t("clm.number"), render: (r) => (claimBase ? <Link to={`${claimBase}/${r.id}`} className="mono">{r.claimNumber}</Link> : <span className="mono">{r.claimNumber}</span>) },
    { key: "category", header: t("clm.category") },
    { key: "incidentDate", header: t("clm.incident"), render: (r) => formatDate(r.incidentDate) },
    { key: "claimAmount", header: t("clm.claimed"), align: "right", render: (r) => formatMoney(r.claimAmount) },
    { key: "approvedAmount", header: t("clm.approved"), align: "right", render: (r) => (r.approvedAmount != null ? formatMoney(r.approvedAmount) : "—") },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
  ];

  return (
    <div className="stack-lg">
      <PageHeader
        title={<span className="row" style={{ gap: 12 }}><TypeIcon icon={p.typeIcon} size={18} /> {p.policyNumber}</span>}
        subtitle={`${localized(p, "planName", lang)} · ${localized({ n: p.typeName, nBn: p.typeNameBn }, "n", lang)}`}
        actions={<>
          <StatusBadge status={p.status} />
          {canDownload && <Button variant="outline" icon={FileDown} loading={downloading} onClick={download}>{t("pol.download")}</Button>}
          {mode === "customer" && d.actions.canPay && nextOpen && <Button icon={Wallet} onClick={() => setPaying(nextOpen)}>{t("pol.payNow")}</Button>}
          {mode === "customer" && d.actions.canClaim && <Button variant="secondary" icon={ClipboardPlus} to={`/app/claims/new?policyId=${p.id}`}>{t("pol.claim")}</Button>}
          {mode === "customer" && d.actions.canRenew && <Button variant="accent" icon={RefreshCcw} onClick={() => setDialog("renew")}>{t("pol.renew")}</Button>}
          {mode === "customer" && d.actions.canCancel && <Button variant="ghost" icon={Ban} onClick={() => setDialog("cancel")}>{t("pol.cancel")}</Button>}
          {mode === "admin" && p.status === "Pending" && <>
            <Button icon={CheckCircle2} onClick={() => setDialog("approve")}>{t("adm.approve")}</Button>
            <Button variant="outline" icon={XCircle} onClick={() => setDialog("reject")}>{t("adm.reject")}</Button>
          </>}
          {mode === "admin" && <Button variant="ghost" icon={UserCog} onClick={() => { setAgentId(p.agentId ? String(p.agentId) : ""); setDialog("agent"); }}>{t("adm.assignAgent")}</Button>}
          {mode === "admin" && d.actions.canCancel && <Button variant="ghost" icon={Ban} onClick={() => setDialog("adminCancel")}>{t("pol.cancel")}</Button>}
        </>}
      />

      {p.status === "Pending" && <Alert tone="info" title={t("pol.awaitingApproval")}>{t("pol.awaitingApprovalMsg")}</Alert>}
      {p.status === "Approved" && <Alert tone="success">{t("pol.approvedMsg")}</Alert>}
      {p.status === "Lapsed" && <Alert tone="danger">{t("pol.lapsedMsg")}</Alert>}
      {d.statusReason && !["Approved"].includes(p.status) && <Alert tone={p.status === "Rejected" || p.status === "Cancelled" ? "danger" : "info"} title={t("pol.statusReason")}>{d.statusReason}</Alert>}

      <div className="grid grid-4">
        <StatCard index={0} label={t("plan.coverage")} value={formatMoney(p.coverageAmount)} icon={ShieldCheck} tone="secondary" />
        <StatCard index={1} label={t("pol.paid")} value={formatMoney(s.paidTotal)} icon={Wallet} tone="accent" hint={`${s.paidCount}/${s.installmentCount}`} />
        <StatCard index={2} label={t("pol.nextDue")} value={s.nextDueDate ? formatDate(s.nextDueDate) : "—"} icon={CalendarCheck} tone="info"
          hint={s.nextDueAmount != null ? formatMoney(s.nextDueAmount) : undefined} />
        <StatCard index={3} label={t("pol.remaining")} value={formatMoney(s.remainingCoverage)} icon={ShieldCheck} tone="primary"
          hint={s.claimedTotal ? `${t("pol.claimed")}: ${formatMoney(s.claimedTotal)}` : undefined} />
      </div>

      <Tabs value={tab} onChange={setTab} tabs={[
        { value: "overview", label: t("pol.overview") },
        { value: "schedule", label: t("pol.schedule"), count: d.premiums.filter((x) => x.status === "Overdue").length },
        { value: "documents", label: t("pol.documents"), count: d.documents.length },
        { value: "claims", label: t("pol.claims"), count: d.claims.length },
      ]} />

      {tab === "overview" && (
        <div className="grid grid-2">
          <Card title={t("common.details")}>
            <Facts items={[
              [t("pol.number"), <span key="n" className="mono">{p.policyNumber}</span>],
              [t("common.plan"), localized(p, "planName", lang)],
              [t("plan.frequency"), t(`freq.${p.paymentFrequency}`)],
              [t("plan.installment"), formatMoney(p.installmentAmount)],
              [t("plan.annual"), formatMoney(p.annualPremium)],
              d.discountPercent > 0 && [t("pol.discount"), `${d.discountPercent}%`],
              [t("pol.period"), p.startDate ? `${formatDate(p.startDate)} – ${formatDate(p.endDate)}` : "—"],
              d.insuredItem && [d.plan.insuredItemLabel || t("apply.insuredItem"), d.insuredItem],
              [t("common.agent"), p.agentName || "—"],
              [t("pol.appliedOn", { date: "" }).trim(), formatDateTime(p.appliedAt)],
              d.activatedAt && [t("status.Active"), formatDateTime(d.activatedAt)],
              d.renewedFromNumber && [t("pol.renewedFrom", { number: "" }).trim(), <Link key="rf" to={`${base}/policies/${p.renewedFromPolicyId}`}>{d.renewedFromNumber}</Link>],
              d.renewedToNumber && [t("pol.renewedTo", { number: "" }).trim(), <Link key="rt" to={`${base}/policies/${d.renewedToPolicyId}`}>{d.renewedToNumber}</Link>],
              d.applicationNote && [t("common.note"), d.applicationNote],
            ]} />
          </Card>
          <Card title={t("pol.customer")}>
            <Facts items={[
              [t("common.name"), mode === "admin" ? <Link key="c" to={`/admin/customers/${d.customer.id}`}>{d.customer.fullName}</Link> : d.customer.fullName],
              [t("common.code"), d.customer.customerCode],
              [t("auth.dob"), formatDate(d.customer.dateOfBirth)],
              [t("auth.nid"), <span key="nid" className="mono">{d.customer.nidMasked}</span>],
              mode !== "customer" && [t("common.phone"), d.customer.phone],
              mode !== "customer" && [t("common.email"), d.customer.email],
              [t("dash.kycStatus"), <StatusBadge key="k" status={d.customer.kycStatus} />],
            ]} />
          </Card>
          <Card title={localized(d.plan, "name", lang)} className="span-2" style={{ gridColumn: "1 / -1" }}>
            <PlanDetails plan={d.plan} />
          </Card>
        </div>
      )}

      {tab === "schedule" && (
        <Card flush>
          <DataTable columns={premiumCols} rows={d.premiums} emptyTitle={t("prem.empty")} />
        </Card>
      )}

      {tab === "documents" && (
        <Card title={t("pol.documents")}>
          <div className="stack-lg">
            {mode === "officer" || mode === "agent" ? <p className="text-sm text-muted">{d.documents.length} {t("common.documents").toLowerCase()}</p>
              : <DocumentList docs={d.documents} getUrl={docUrl} />}
            {mode === "customer" && d.actions.canUpload && (
              <DocumentUpload types={POLICY_DOC_TYPES} onUpload={async (files, kind) => { await policyApi.upload(id, files, kind); policy.reload(); }} />
            )}
          </div>
        </Card>
      )}

      {tab === "claims" && (
        <Card flush>
          <DataTable columns={claimCols} rows={d.claims} emptyTitle={t("clm.empty")} />
        </Card>
      )}

      <PayPremiumModal premium={paying} pay={premiumApi.pay} onClose={() => setPaying(null)} onPaid={() => policy.reload()} />
      <RecordPaymentModal premium={recording} onClose={() => setRecording(null)} onDone={policy.reload} />

      <ConfirmDialog open={dialog === "renew"} title={t("pol.renewConfirm", { number: p.policyNumber })} message={t("pol.renewMsg")} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={() => run(() => policyApi.renew(id), { success: t("pol.renewed"), onSuccess: done })} />
      <ReasonDialog open={dialog === "cancel"} title={t("pol.cancel")} message={t("pol.cancelMsg")} confirmLabel={t("pol.cancel")} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={(reason) => run(() => policyApi.cancel(id, reason), { success: t("pol.cancelled"), onSuccess: done })} />
      <ReasonDialog open={dialog === "adminCancel"} title={t("pol.cancel")} message={t("pol.cancelMsg")} confirmLabel={t("pol.cancel")} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={(reason) => run(() => adminApi.cancelPolicy(id, reason), { onSuccess: done })} />
      <ReasonDialog open={dialog === "reject"} title={t("adm.reject")} message={`${p.policyNumber} — ${p.customerName}`} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={(reason) => run(() => adminApi.rejectPolicy(id, reason), { onSuccess: done })} />
      <Modal open={dialog === "approve"} onClose={() => setDialog(null)} title={t("adm.approveTitle")} closeDisabled={busy}
        footer={<>
          <Button variant="outline" onClick={() => setDialog(null)} disabled={busy}>{t("common.cancel")}</Button>
          <Button icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.approvePolicy(id, approve), { onSuccess: done })}>{t("adm.approve")}</Button>
        </>}>
        <div className="stack">
          <p className="text-muted">{p.policyNumber} — {p.customerName} · {formatMoney(p.coverageAmount)}</p>
          <Input label={t("adm.startDate")} type="date" value={approve.startDate} onChange={(e) => setApprove((a) => ({ ...a, startDate: e.target.value }))} />
          <Textarea label={t("adm.approveNote")} rows={2} value={approve.note} onChange={(e) => setApprove((a) => ({ ...a, note: e.target.value }))} />
        </div>
      </Modal>
      <Modal open={dialog === "agent"} onClose={() => setDialog(null)} title={t("adm.assignAgent")} closeDisabled={busy}
        footer={<>
          <Button variant="outline" onClick={() => setDialog(null)} disabled={busy}>{t("common.cancel")}</Button>
          <Button loading={busy} onClick={() => run(() => adminApi.assignPolicyAgent(id, agentId ? Number(agentId) : null), { onSuccess: done })}>{t("common.save")}</Button>
        </>}>
        <Select label={t("common.agent")} value={agentId} onChange={(e) => setAgentId(e.target.value)} placeholder={t("adm.noAgent")}
          options={(agents.data || []).map((a) => ({ value: String(a.id), label: `${a.fullName} (${a.agentCode}) · ${a.region}` }))} />
      </Modal>
    </div>
  );
}
