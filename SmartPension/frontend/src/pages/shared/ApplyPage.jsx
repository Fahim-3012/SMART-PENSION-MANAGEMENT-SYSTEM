import { useEffect, useState } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router-dom";
import { ArrowRight, Send } from "lucide-react";
import { agentApi, catalogApi, customerApi, nomineeApi, policyApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, Checkbox, ErrorState, Input, PageHeader, Select, Skeleton, Textarea } from "../../components/ui";
import { DocumentUpload } from "../../components/insurance/Widgets";
import { PlanDetails, QuoteCalculator } from "./PlansCatalog";
import { localized, POLICY_DOC_TYPES, toInputDate } from "../../lib/format";

/** Policy application: customer for themselves, or an agent for one of their customers. */
export default function ApplyPage({ mode = "customer" }) {
  const { planId } = useParams();
  const [params] = useSearchParams();
  const { t, lang } = useI18n();
  const toast = useToast();
  const navigate = useNavigate();
  const plan = useApi(() => catalogApi.plan(planId), [planId]);
  const isAgent = mode === "agent";

  const [customerId, setCustomerId] = useState(params.get("customerId") || "");
  const customers = useApi(() => (isAgent ? agentApi.customers({ pageSize: 100, status: "Active" }) : Promise.resolve(null)), [isAgent]);
  const agentCustomer = useApi(() => (isAgent && customerId ? agentApi.customer(customerId) : Promise.resolve(null)), [customerId]);
  const me = useApi(() => (!isAgent ? customerApi.profile() : Promise.resolve(null)), [isAgent]);
  const nominees = useApi(() => (!isAgent ? nomineeApi.list() : Promise.resolve(null)), [isAgent]);

  const [choice, setChoice] = useState({ coverage: 0, frequency: "" });
  const [quote, setQuote] = useState(null);
  const [form, setForm] = useState({ insuredItem: "", note: "", acceptedTerms: false });
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [created, setCreated] = useState(null);

  useEffect(() => { setError(""); }, [customerId]);

  if (plan.error) return <Card><ErrorState error={plan.error} onRetry={plan.reload} /></Card>;
  if (!plan.data) return <Skeleton height={420} radius={18} />;
  const p = plan.data;
  const profile = isAgent ? agentCustomer.data?.profile : me.data;
  const dob = profile?.dateOfBirth ? toInputDate(profile.dateOfBirth) : undefined;

  const submit = async (e) => {
    e.preventDefault();
    const v = {};
    if (isAgent && !customerId) v.customerId = t("common.required");
    if (p.insuredItemLabel && !form.insuredItem.trim()) v.insuredItem = t("common.required");
    if (!form.acceptedTerms) v.acceptedTerms = t("common.required");
    if (!quote) v.coverage = t("common.required");
    setErrors(v);
    if (Object.keys(v).length) return;
    setBusy(true); setError("");
    try {
      const body = { planId: p.id, coverageAmount: choice.coverage, paymentFrequency: choice.frequency, ...form };
      const res = isAgent ? await agentApi.apply({ ...body, customerId: Number(customerId) }) : await policyApi.apply(body);
      toast.success(t("apply.submitted"));
      if (isAgent) navigate(`/agent/policies/${res.id}`);
      else setCreated(res);
    } catch (err) { setErrors(getFieldErrors(err)); setError(getErrorMessage(err)); }
    finally { setBusy(false); }
  };

  if (created) {
    return (
      <div className="stack-lg">
        <PageHeader title={t("apply.title", { plan: localized(p, "name", lang) })} subtitle={created.policyNumber} />
        <Alert tone="success" title={t("apply.submitted")}>{t("pol.awaitingApprovalMsg")}</Alert>
        <Card title={t("apply.docsTitle")} subtitle={t("apply.docsSub")}>
          <DocumentUpload types={POLICY_DOC_TYPES} onUpload={(files, kind) => policyApi.upload(created.id, files, kind)} />
        </Card>
        <Button to={`/app/policies/${created.id}`} iconRight={ArrowRight} style={{ alignSelf: "flex-start" }}>{t("apply.goPolicy")}</Button>
      </div>
    );
  }

  const nomineeMissing = !isAgent && p.requiresNominee && nominees.data && nominees.data.length === 0;
  return (
    <div className="stack-lg">
      <PageHeader title={t("apply.title", { plan: localized(p, "name", lang) })} subtitle={t("apply.sub")} />
      {!isAgent && me.data && me.data.kycStatus !== "Verified" && <Alert tone="warning">{t("apply.kycWarn")}</Alert>}
      {nomineeMissing && <Alert tone="warning" action={<Button size="sm" variant="outline" to="/app/nominees">{t("nom.add")}</Button>}>{t("apply.nomineeWarn")}</Alert>}
      <div className="grid grid-main">
        <Card>
          <form className="stack" onSubmit={submit} noValidate>
            {isAgent && (
              <Select label={t("apply.forCustomer")} required value={customerId} onChange={(e) => setCustomerId(e.target.value)} error={errors.customerId}
                placeholder={t("apply.chooseCustomer")}
                options={(customers.data?.items || []).map((c) => ({ value: String(c.id), label: `${c.fullName} (${c.customerCode})` }))} />
            )}
            {(!isAgent || dob) && (
              <QuoteCalculator key={`${p.id}-${dob || "me"}`} plan={p} dateOfBirth={dob} onQuote={setQuote} onChange={setChoice} />
            )}
            {errors.coverage && <span className="field__error">{errors.coverage}</span>}
            {p.insuredItemLabel && (
              <Input label={p.insuredItemLabel} required value={form.insuredItem} onChange={(e) => setForm((f) => ({ ...f, insuredItem: e.target.value }))} error={errors.insuredItem} />
            )}
            <Textarea label={t("apply.note")} rows={3} maxLength={1000} value={form.note} onChange={(e) => setForm((f) => ({ ...f, note: e.target.value }))} />
            <Checkbox label={t("apply.accept")} checked={form.acceptedTerms} onChange={(v) => setForm((f) => ({ ...f, acceptedTerms: v }))} error={errors.acceptedTerms} />
            {error && <Alert tone="danger">{error}</Alert>}
            <Button type="submit" icon={Send} loading={busy} disabled={nomineeMissing} style={{ alignSelf: "flex-start" }}>{t("apply.submit")}</Button>
          </form>
        </Card>
        <Card title={localized(p, "name", lang)}>
          <PlanDetails plan={p} />
        </Card>
      </div>
    </div>
  );
}
