import { useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { FileStack, Pencil, ShieldPlus, UserPlus, Users } from "lucide-react";
import { agentApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, DataTable, ErrorState, Input, Modal, PageHeader, Pagination, Select, Skeleton, StatusBadge, Tabs, Textarea } from "../../components/ui";
import { Facts } from "../../components/insurance/Widgets";
import { matches, patterns, required, validate } from "../../lib/validators";
import { GENDERS } from "../../lib/format";

const blankCustomer = { fullName: "", email: "", phone: "", nidNumber: "", dateOfBirth: "", gender: "", address: "", occupation: "", monthlyIncome: "" };

/** Registration form used by agents (and admins) to create a customer account. */
export function CreateCustomerModal({ open, onClose, onCreated, create, extra }) {
  const { t } = useI18n();
  const toast = useToast();
  const [form, setForm] = useState(blankCustomer);
  const [errors, setErrors] = useState({});
  const [error, setError] = useState("");
  const [saving, setSaving] = useState(false);
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const submit = async (e) => {
    e.preventDefault();
    const v = validate(form, {
      fullName: [required(t("common.required"))], email: [required(t("common.required")), matches(patterns.email, "Enter a valid email address.")],
      phone: [required(t("common.required")), matches(patterns.phone, "Enter a valid Bangladeshi mobile number.")],
      nidNumber: [required(t("common.required")), matches(patterns.nid, t("auth.nidHint"))], dateOfBirth: [required(t("common.required"))],
      gender: [required(t("common.required"))], address: [required(t("common.required"))], occupation: [required(t("common.required"))],
    });
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true); setError("");
    try {
      const res = await create({ ...form, monthlyIncome: form.monthlyIncome === "" ? null : Number(form.monthlyIncome) });
      toast.success(res?.message || t("agt.customerCreated"));
      setForm(blankCustomer);
      onCreated(res);
    } catch (err) { setErrors(getFieldErrors(err)); setError(getErrorMessage(err)); }
    finally { setSaving(false); }
  };

  return (
    <Modal open={open} onClose={onClose} title={t("agt.addCustomer")} size="lg" closeDisabled={saving}
      footer={<><Button variant="outline" onClick={onClose} disabled={saving}>{t("common.cancel")}</Button><Button type="submit" form="cust-form" icon={UserPlus} loading={saving}>{t("common.save")}</Button></>}>
      <form id="cust-form" className="stack" onSubmit={submit} noValidate>
        {error && <Alert tone="danger">{error}</Alert>}
        <div className="form-grid">
          <Input label={t("auth.fullName")} required value={form.fullName} onChange={set("fullName")} error={errors.fullName} />
          <Input label={t("auth.email")} type="email" required value={form.email} onChange={set("email")} error={errors.email} />
          <Input label={t("auth.mobile")} type="tel" required value={form.phone} onChange={set("phone")} error={errors.phone} />
          <Input label={t("auth.nid")} required value={form.nidNumber} onChange={set("nidNumber")} error={errors.nidNumber} />
          <Input label={t("auth.dob")} type="date" required value={form.dateOfBirth} onChange={set("dateOfBirth")} error={errors.dateOfBirth} />
          <Select label={t("auth.gender")} required value={form.gender} onChange={set("gender")} error={errors.gender} placeholder={t("auth.select")}
            options={GENDERS.map((g) => ({ value: g, label: t(`gender.${g}`) }))} />
          <Input label={t("auth.occupation")} required value={form.occupation} onChange={set("occupation")} error={errors.occupation} />
          <Input label={t("auth.income")} type="number" min="0" value={form.monthlyIncome} onChange={set("monthlyIncome")} />
        </div>
        <Textarea label={t("auth.address")} required rows={2} value={form.address} onChange={set("address")} error={errors.address} />
        {extra}
      </form>
    </Modal>
  );
}

export function AgentCustomersPage() {
  const { t, formatDate, formatNumber } = useI18n();
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const [search, setSearch] = useState(params.get("search") || "");
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => agentApi.customers({ search: q, page, pageSize }), [q, page]);
  const creating = params.get("new") === "1";

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.myCustomers")} actions={<Button icon={UserPlus} onClick={() => setParams({ new: "1" })}>{t("agt.addCustomer")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("adm.searchPh")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Users}
          onRowClick={(r) => navigate(`/agent/customers/${r.id}`)} columns={[
            { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted mono">{r.customerCode}</div></> },
            { key: "phone", header: t("common.phone") },
            { key: "email", header: t("common.email") },
            { key: "policies", header: t("nav.agentPolicies"), align: "right", render: (r) => `${formatNumber(r.activePolicyCount)} / ${formatNumber(r.policyCount)}` },
            { key: "kycStatus", header: t("dash.kycStatus"), render: (r) => <StatusBadge status={r.kycStatus} /> },
            { key: "createdAt", header: t("common.created"), render: (r) => formatDate(r.createdAt) },
          ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <CreateCustomerModal open={creating} onClose={() => setParams({})} create={agentApi.createCustomer}
        onCreated={(c) => { setParams({}); list.reload(); if (c?.id) navigate(`/agent/customers/${c.id}`); }} />
    </div>
  );
}

export function AgentCustomerDetailPage() {
  const { id } = useParams();
  const { t, formatMoney, formatDate } = useI18n();
  const toast = useToast();
  const detail = useApi(() => agentApi.customer(id), [id]);
  const [editing, setEditing] = useState(false);
  const [form, setForm] = useState({ phone: "", address: "", occupation: "", monthlyIncome: "" });
  const [saving, setSaving] = useState(false);

  if (detail.error) return <Card><ErrorState error={detail.error} onRetry={detail.reload} /></Card>;
  if (!detail.data) return <Skeleton height={420} radius={18} />;
  const d = detail.data;
  const p = d.profile;

  const startEdit = () => { setForm({ phone: p.phone, address: p.address, occupation: p.occupation, monthlyIncome: p.monthlyIncome ?? "" }); setEditing(true); };
  const save = async () => {
    setSaving(true);
    try { await agentApi.updateCustomer(id, { ...form, monthlyIncome: form.monthlyIncome === "" ? null : Number(form.monthlyIncome) }); toast.success(t("prof.updated")); setEditing(false); detail.reload(); }
    catch (e) { toast.error(getErrorMessage(e)); }
    finally { setSaving(false); }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={p.fullName} subtitle={`${p.customerCode} · ${p.email}`}
        actions={<>
          <StatusBadge status={p.status} />
          <Button variant="outline" icon={Pencil} onClick={startEdit}>{t("common.edit")}</Button>
          <Button icon={ShieldPlus} to={`/agent/plans?customerId=${id}`}>{t("agt.applyFor")}</Button>
        </>} />
      <div className="grid grid-2">
        <Card title={t("prof.personal")}>
          <Facts items={[
            [t("auth.nid"), <span key="n" className="mono">{p.nidNumber}</span>], [t("auth.dob"), `${formatDate(p.dateOfBirth)} (${p.age})`],
            [t("auth.gender"), t(`gender.${p.gender}`)], [t("auth.occupation"), p.occupation], [t("auth.income"), p.monthlyIncome != null ? formatMoney(p.monthlyIncome) : "—"],
            [t("auth.mobile"), p.phone], [t("auth.address"), p.address], [t("dash.kycStatus"), <StatusBadge key="k" status={p.kycStatus} />],
          ]} />
        </Card>
        <Card title={t("dash.myPolicies")}>
          <Facts items={[[t("pol.paid"), formatMoney(d.premiumsPaid)], [t("dash.claimsPaid"), formatMoney(d.claimsPaid)]]} />
        </Card>
      </div>
      <Card flush title={t("nav.agentPolicies")}>
        <DataTable rows={d.policies} emptyIcon={FileStack} emptyTitle={t("pol.empty")} columns={[
          { key: "policyNumber", header: t("pol.number"), render: (r) => <Link to={`/agent/policies/${r.id}`} className="mono">{r.policyNumber}</Link> },
          { key: "planName", header: t("common.plan") },
          { key: "coverageAmount", header: t("plan.coverage"), align: "right", render: (r) => formatMoney(r.coverageAmount) },
          { key: "period", header: t("pol.period"), render: (r) => (r.startDate ? `${formatDate(r.startDate)} – ${formatDate(r.endDate)}` : "—") },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
        ]} />
      </Card>
      <Card flush title={t("dash.upcoming")}>
        <DataTable rows={d.recentPremiums} emptyTitle={t("prem.empty")} columns={[
          { key: "policyNumber", header: t("common.policy"), render: (r) => <span className="mono">{r.policyNumber}</span> },
          { key: "installmentNumber", header: t("pol.inst"), render: (r) => `#${r.installmentNumber}` },
          { key: "dueDate", header: t("pol.dueDate"), render: (r) => formatDate(r.dueDate) },
          { key: "amountDue", header: t("pol.amountDue"), align: "right", render: (r) => formatMoney(r.amountDue) },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
        ]} />
      </Card>
      <Modal open={editing} onClose={() => setEditing(false)} title={t("common.edit")} closeDisabled={saving}
        footer={<><Button variant="outline" onClick={() => setEditing(false)} disabled={saving}>{t("common.cancel")}</Button><Button loading={saving} onClick={save}>{t("common.save")}</Button></>}>
        <div className="stack">
          <Input label={t("auth.mobile")} value={form.phone} onChange={(e) => setForm((f) => ({ ...f, phone: e.target.value }))} />
          <Input label={t("auth.occupation")} value={form.occupation} onChange={(e) => setForm((f) => ({ ...f, occupation: e.target.value }))} />
          <Input label={t("auth.income")} type="number" value={form.monthlyIncome} onChange={(e) => setForm((f) => ({ ...f, monthlyIncome: e.target.value }))} />
          <Textarea label={t("auth.address")} rows={2} value={form.address} onChange={(e) => setForm((f) => ({ ...f, address: e.target.value }))} />
        </div>
      </Modal>
    </div>
  );
}

export function AgentPoliciesPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const navigate = useNavigate();
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => agentApi.policies({ status, search: q, page, pageSize }), [status, q, page]);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.agentPolicies")} actions={<Button icon={ShieldPlus} to="/agent/plans">{t("agt.applyFor")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["", "Pending", "Approved", "Active", "renewal", "Lapsed", "Expired"]
            .map((s) => ({ value: s, label: s === "renewal" ? t("agt.renewals") : s ? t(`status.${s}`) : t("common.all") }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={FileStack}
          onRowClick={(r) => navigate(`/agent/policies/${r.id}`)} columns={[
            { key: "policyNumber", header: t("pol.number"), render: (r) => <span className="mono">{r.policyNumber}</span> },
            { key: "customerName", header: t("common.customer") },
            { key: "planName", header: t("common.plan") },
            { key: "coverageAmount", header: t("plan.coverage"), align: "right", render: (r) => formatMoney(r.coverageAmount) },
            { key: "endDate", header: t("pol.period"), render: (r) => (r.startDate ? `${formatDate(r.startDate)} – ${formatDate(r.endDate)}` : "—") },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
    </div>
  );
}
