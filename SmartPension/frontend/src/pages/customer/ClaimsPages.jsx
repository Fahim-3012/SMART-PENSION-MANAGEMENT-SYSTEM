import { useEffect, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { ArrowRight, ClipboardCheck, ClipboardPlus, Send, Undo2 } from "lucide-react";
import { claimApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import {
  Alert, Button, Card, ConfirmDialog, DataTable, ErrorState, Input, PageHeader, Select, Skeleton, StatusBadge, Tabs, Textarea,
} from "../../components/ui";
import { ClaimCalculation, ClaimTimeline, DocumentList, DocumentUpload, Facts } from "../../components/insurance/Widgets";
import { CLAIM_DOC_TYPES, toInputDate } from "../../lib/format";

export function ClaimsPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const navigate = useNavigate();
  const [status, setStatus] = useState("");
  const list = useApi(() => claimApi.list(status), [status]);
  const columns = [
    { key: "claimNumber", header: t("clm.number"), render: (r) => <span className="mono">{r.claimNumber}</span> },
    { key: "policyNumber", header: t("common.policy"), render: (r) => <><span className="mono text-sm">{r.policyNumber}</span><div className="text-xs text-muted">{r.planName}</div></> },
    { key: "category", header: t("clm.category") },
    { key: "incidentDate", header: t("clm.incident"), render: (r) => formatDate(r.incidentDate) },
    { key: "claimAmount", header: t("clm.claimed"), align: "right", render: (r) => formatMoney(r.claimAmount) },
    { key: "approvedAmount", header: t("clm.approved"), align: "right", render: (r) => (r.approvedAmount != null ? formatMoney(r.approvedAmount) : "—") },
    { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
  ];
  return (
    <div className="stack-lg">
      <PageHeader title={t("clm.title")} subtitle={t("clm.sub")} actions={<Button to="/app/claims/new" icon={ClipboardPlus}>{t("clm.new")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={setStatus} tabs={["", "Submitted", "UnderReview", "Recommended", "Approved", "Paid", "Rejected", "Withdrawn"]
            .map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
        </div>
        <DataTable columns={columns} rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload}
          onRowClick={(r) => navigate(`/app/claims/${r.id}`)} emptyIcon={ClipboardCheck} emptyTitle={t("clm.empty")} emptyMessage={t("clm.emptyMsg")} />
      </Card>
    </div>
  );
}

export function NewClaimPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const toast = useToast();
  const [params] = useSearchParams();
  const options = useApi(() => claimApi.options(), []);
  const [form, setForm] = useState({ policyId: params.get("policyId") || "", category: "", incidentDate: "", claimAmount: "", description: "", bankAccountId: "" });
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [created, setCreated] = useState(null);
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const o = options.data;
  const policy = o?.policies.find((p) => String(p.policyId) === String(form.policyId));
  const verifiedBanks = (o?.bankAccounts || []).filter((b) => b.status === "Verified");

  useEffect(() => {
    if (!o) return;
    setForm((f) => ({
      ...f,
      policyId: f.policyId || (o.policies.length === 1 ? String(o.policies[0].policyId) : ""),
      bankAccountId: f.bankAccountId || (verifiedBanks[0] ? String(verifiedBanks[0].id) : ""),
    }));
  }, [o]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => { if (policy && !policy.categories.includes(form.category)) setForm((f) => ({ ...f, category: policy.categories[0] })); }, [policy]); // eslint-disable-line react-hooks/exhaustive-deps

  const submit = async (e) => {
    e.preventDefault();
    const v = {};
    if (!form.policyId) v.policyId = t("common.required");
    if (!form.incidentDate) v.incidentDate = t("common.required");
    if (!(Number(form.claimAmount) > 0)) v.claimAmount = t("common.required");
    else if (policy && Number(form.claimAmount) > policy.remainingCoverage) v.claimAmount = t("clm.remaining", { amount: formatMoney(policy.remainingCoverage) });
    if (form.description.trim().length < 20) v.description = t("clm.descHint");
    if (!form.bankAccountId) v.bankAccountId = t("clm.noVerifiedBank");
    setErrors(v);
    if (Object.keys(v).length) return;
    setBusy(true); setError("");
    try {
      const res = await claimApi.submit({ ...form, policyId: Number(form.policyId), bankAccountId: Number(form.bankAccountId), claimAmount: Number(form.claimAmount) });
      toast.success(t("clm.submitted"));
      setCreated(res);
    } catch (err) { setErrors(getFieldErrors(err)); setError(getErrorMessage(err)); }
    finally { setBusy(false); }
  };

  if (options.error) return <Card><ErrorState error={options.error} onRetry={options.reload} /></Card>;
  if (!o) return <Skeleton height={420} radius={18} />;

  if (created) {
    return (
      <div className="stack-lg">
        <PageHeader title={created.claimNumber} subtitle={t("clm.uploadNow")} />
        <Alert tone="success">{t("clm.submitted")}</Alert>
        <Card title={t("common.documents")} subtitle={t("clm.docsHint")}>
          <DocumentUpload types={CLAIM_DOC_TYPES} onUpload={(files, kind) => claimApi.upload(created.id, files, kind)} />
        </Card>
        <Button to={`/app/claims/${created.id}`} iconRight={ArrowRight} style={{ alignSelf: "flex-start" }}>{t("clm.progress")}</Button>
      </div>
    );
  }

  const blocked = o.policies.length === 0 || verifiedBanks.length === 0 || (o.kycRequired && o.kycStatus !== "Verified");
  return (
    <div className="stack-lg">
      <PageHeader title={t("clm.new")} subtitle={t("clm.sub")} />
      {o.policies.length === 0 && <Alert tone="warning" action={<Button size="sm" variant="outline" to="/app/plans">{t("nav.plans")}</Button>}>{t("clm.noPolicy")}</Alert>}
      {o.kycRequired && o.kycStatus !== "Verified" && <Alert tone="warning" action={<Button size="sm" variant="outline" to="/app/identity">{t("nav.identity")}</Button>}>{t("clm.kycNeeded")}</Alert>}
      {verifiedBanks.length === 0 && <Alert tone="warning" action={<Button size="sm" variant="outline" to="/app/bank-accounts">{t("clm.addBank")}</Button>}>{t("clm.noVerifiedBank")}</Alert>}
      <div className="grid grid-main">
        <Card>
          <form className="stack" onSubmit={submit} noValidate>
            <div className="form-grid">
              <Select label={t("common.policy")} required value={form.policyId} onChange={set("policyId")} error={errors.policyId} placeholder={t("auth.select")}
                options={o.policies.map((p) => ({ value: String(p.policyId), label: `${p.policyNumber} · ${p.planName}` }))} />
              <Select label={t("clm.category")} required value={form.category} onChange={set("category")} disabled={!policy}
                options={(policy?.categories || []).map((c) => ({ value: c, label: c }))} />
              <Input label={t("clm.incident")} type="date" required value={form.incidentDate} onChange={set("incidentDate")} error={errors.incidentDate}
                min={policy ? toInputDate(policy.claimsFrom) : undefined} max={toInputDate(new Date())}
                hint={policy ? t("clm.claimsFrom", { date: formatDate(policy.claimsFrom) }) : undefined} />
              <Input label={t("clm.amount")} type="number" min="1" required value={form.claimAmount} onChange={set("claimAmount")} error={errors.claimAmount}
                hint={policy ? t("clm.remaining", { amount: formatMoney(policy.remainingCoverage) }) : undefined} />
            </div>
            {policy?.hasOverdue && <Alert tone="danger">{t("clm.overduePolicy")}</Alert>}
            <Textarea label={t("clm.description")} required rows={5} maxLength={2000} value={form.description} onChange={set("description")} error={errors.description} hint={t("clm.descHint")} />
            <Select label={t("clm.payoutAccount")} required value={form.bankAccountId} onChange={set("bankAccountId")} error={errors.bankAccountId} placeholder={t("auth.select")}
              options={verifiedBanks.map((b) => ({ value: String(b.id), label: `${b.bankName} · ${b.accountNumber}${b.isPrimary ? ` (${t("bank.primary")})` : ""}` }))} />
            {error && <Alert tone="danger">{error}</Alert>}
            <Button type="submit" icon={Send} loading={busy} disabled={blocked} style={{ alignSelf: "flex-start" }}>{t("clm.submit")}</Button>
          </form>
        </Card>
        <Card title={t("clm.rulesTitle")}>
          <ul className="stack-sm">
            <li>{t("clm.rule1")}</li><li>{t("clm.rule2")}</li><li>{t("clm.rule3")}</li>
          </ul>
          {policy && (
            <Facts items={[
              [t("pol.period"), `${formatDate(policy.startDate)} – ${formatDate(policy.endDate)}`],
              [t("pol.remaining"), formatMoney(policy.remainingCoverage)],
            ]} />
          )}
        </Card>
      </div>
    </div>
  );
}

export function ClaimDetailPage() {
  const { id } = useParams();
  const { t, formatMoney, formatDate, formatDateTime } = useI18n();
  const claim = useApi(() => claimApi.get(id), [id]);
  const { busy, run } = useAction();
  const [withdrawing, setWithdrawing] = useState(false);

  if (claim.error) return <Card><ErrorState error={claim.error} onRetry={claim.reload} /></Card>;
  if (!claim.data) return <Skeleton height={420} radius={18} />;
  const d = claim.data;
  const c = d.claim;
  const reviewing = c.status === "Submitted" || c.status === "UnderReview";

  return (
    <div className="stack-lg">
      <PageHeader title={c.claimNumber} subtitle={`${c.policyNumber} · ${c.planName}`}
        actions={<>
          <StatusBadge status={c.status} />
          {reviewing && <Button variant="ghost" icon={Undo2} onClick={() => setWithdrawing(true)}>{t("clm.withdraw")}</Button>}
        </>} />
      {c.status === "Rejected" && d.decisionReason && <Alert tone="danger" title={t("clm.tlRejected")}>{d.decisionReason}</Alert>}
      {c.status === "Approved" && <Alert tone="success" title={t("clm.tlApproved")}>{formatMoney(c.approvedAmount)}</Alert>}
      <div className="grid grid-main">
        <div className="stack-lg">
          <Card title={t("common.details")}>
            <Facts items={[
              [t("common.policy"), <Link key="p" to={`/app/policies/${c.policyId}`}>{c.policyNumber}</Link>],
              [t("clm.category"), c.category],
              [t("clm.incident"), formatDate(c.incidentDate)],
              [t("clm.claimed"), formatMoney(c.claimAmount)],
              c.approvedAmount != null && [t("clm.approved"), <strong key="a">{formatMoney(c.approvedAmount)}</strong>],
              [t("clm.payoutAccount"), d.bankAccount ? `${d.bankAccount.bankName} · ${d.bankAccount.accountNumber}` : "—"],
              [t("status.Submitted"), formatDateTime(c.submittedAt)],
            ]} />
            <h3 className="card__title mt-4">{t("clm.description")}</h3>
            <p style={{ whiteSpace: "pre-wrap" }}>{d.description}</p>
          </Card>
          <Card title={t("common.documents")} subtitle={reviewing ? t("clm.docsHint") : undefined}>
            <div className="stack-lg">
              <DocumentList docs={d.documents} getUrl={(docId) => claimApi.documentUrl(id, docId)} />
              {reviewing && <DocumentUpload types={CLAIM_DOC_TYPES} onUpload={async (files, kind) => { await claimApi.upload(id, files, kind); claim.reload(); }} />}
            </div>
          </Card>
        </div>
        <div className="stack-lg">
          <Card title={t("clm.progress")}><ClaimTimeline claim={c} detail={d} /></Card>
          {d.calculation && <Card title={t("clm.calc")}><ClaimCalculation calc={d.calculation} /></Card>}
          {d.payment && (
            <Card title={t("clm.payout")}>
              <Facts items={[[t("common.amount"), formatMoney(d.payment.amount)], [t("common.status"), <StatusBadge key="s" status={d.payment.status} />],
                [t("common.reference"), d.payment.reference || "—"], [t("prem.paidOn"), d.payment.paidAt ? formatDateTime(d.payment.paidAt) : "—"]]} />
            </Card>
          )}
        </div>
      </div>
      <ConfirmDialog open={withdrawing} title={t("clm.withdraw")} message={t("clm.withdrawConfirm")} tone="danger" loading={busy}
        onCancel={() => setWithdrawing(false)} onConfirm={() => run(() => claimApi.withdraw(id), { success: t("clm.withdrawn"), onSuccess: () => { setWithdrawing(false); claim.reload(); } })} />
    </div>
  );
}
