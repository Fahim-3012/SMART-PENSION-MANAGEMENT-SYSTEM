import { useState } from "react";
import { BadgeCheck, Briefcase, Coins, HandCoins, KeyRound, Pencil, Plus, Power } from "lucide-react";
import { adminApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Button, Card, DataTable, Input, Modal, PageHeader, Pagination, PasswordInput, Select, StatusBadge, Tabs } from "../../components/ui";

/** Generic create / edit modal for staff records. fields: [{ key, label, type?, createOnly? }] */
function StaffModal({ open, title, fields, initial, onClose, onSave }) {
  const { t } = useI18n();
  const toast = useToast();
  const [form, setForm] = useState(initial);
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);

  const save = async () => {
    setSaving(true);
    try { await onSave(form); onClose(); }
    catch (e) { setErrors(getFieldErrors(e)); toast.error(getErrorMessage(e)); }
    finally { setSaving(false); }
  };
  return (
    <Modal open={open} onClose={onClose} title={title} closeDisabled={saving}
      footer={<><Button variant="outline" onClick={onClose} disabled={saving}>{t("common.cancel")}</Button><Button loading={saving} onClick={save}>{t("common.save")}</Button></>}>
      <div className="form-grid">
        {fields.map((f) => (f.type === "password"
          ? <PasswordInput key={f.key} label={f.label} required value={form[f.key] ?? ""} onChange={(e) => setForm((x) => ({ ...x, [f.key]: e.target.value }))} error={errors[f.key]} hint={t("auth.passwordHint")} autoComplete="new-password" />
          : <Input key={f.key} label={f.label} type={f.type || "text"} value={form[f.key] ?? ""} onChange={(e) => setForm((x) => ({ ...x, [f.key]: e.target.value }))} error={errors[f.key]} />))}
      </div>
    </Modal>
  );
}

export function AgentsPage() {
  const { t, formatMoney, formatNumber, formatDate } = useI18n();
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const q = useDebounced(search);
  const list = useApi(() => adminApi.agents({ status, search: q }), [status, q]);
  const { busy, run } = useAction();
  const [editing, setEditing] = useState(null);
  const blank = { fullName: "", email: "", phone: "", region: "", licenseNumber: "", commissionRatePercent: 5, password: "" };
  const fields = editing === "new"
    ? [{ key: "fullName", label: t("common.name") }, { key: "email", label: t("common.email"), type: "email" }, { key: "phone", label: t("auth.mobile") },
      { key: "region", label: t("adm.region") }, { key: "licenseNumber", label: t("adm.license") }, { key: "commissionRatePercent", label: t("adm.commissionRate"), type: "number" },
      { key: "password", label: t("auth.password"), type: "password" }]
    : [{ key: "fullName", label: t("common.name") }, { key: "phone", label: t("auth.mobile") }, { key: "region", label: t("adm.region") },
      { key: "licenseNumber", label: t("adm.license") }, { key: "commissionRatePercent", label: t("adm.commissionRate"), type: "number" }];
  const save = (form) => {
    const body = { ...form, commissionRatePercent: Number(form.commissionRatePercent) };
    return (editing === "new" ? adminApi.createAgent(body) : adminApi.updateAgent(editing.id, body)).then(list.reload);
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.agents")} subtitle={t("adm.agentsSub")} actions={<Button icon={Plus} onClick={() => setEditing("new")}>{t("adm.addAgent")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={setStatus} tabs={["", "Active", "Suspended"].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <DataTable rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Briefcase} columns={[
          { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted mono">{r.agentCode} · {r.email}</div></> },
          { key: "region", header: t("adm.region"), render: (r) => <>{r.region}<div className="text-xs text-muted">{r.phone}</div></> },
          { key: "customerCount", header: t("agt.customers"), align: "right", render: (r) => formatNumber(r.customerCount) },
          { key: "policies", header: t("agt.activePolicies"), align: "right", render: (r) => `${formatNumber(r.activePolicyCount)} / ${formatNumber(r.policyCount)}` },
          { key: "premiumCollected", header: t("agt.premium"), align: "right", sortable: true, render: (r) => formatMoney(r.premiumCollected) },
          { key: "commission", header: t("agt.commission"), align: "right", render: (r) => <>{formatMoney(r.commissionEarned)}<div className="text-xs text-muted">{t("agt.commissionPending")}: {formatMoney(r.commissionPending)}</div></> },
          { key: "commissionRatePercent", header: t("agt.rate"), align: "right", render: (r) => `${formatNumber(r.commissionRatePercent)}%` },
          { key: "status", header: t("common.status"), render: (r) => <><StatusBadge status={r.status} /><div className="text-xs text-muted">{formatDate(r.joinedAt)}</div></> },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              <Button size="sm" variant="ghost" icon={Pencil} onClick={() => setEditing(r)}>{t("common.edit")}</Button>
              <Button size="sm" variant="ghost" icon={Power} loading={busy} onClick={() => run(() => adminApi.toggleAgent(r.id), { onSuccess: list.reload })}>{r.status === "Active" ? t("adm.suspend") : t("common.activate")}</Button>
              <Button size="sm" variant="ghost" icon={KeyRound} loading={busy} onClick={() => run(() => adminApi.sendPasswordReset(r.userId))}>{t("adm.sendReset")}</Button>
            </div>
          ) },
        ]} />
      </Card>
      <StaffModal key={editing === "new" ? "new" : editing?.id ?? "closed"} open={!!editing} title={editing === "new" ? t("adm.addAgent") : t("adm.editAgent")} fields={fields}
        initial={editing && editing !== "new" ? { ...editing, licenseNumber: editing.licenseNumber || "" } : blank} onClose={() => setEditing(null)} onSave={save} />
    </div>
  );
}

export function OfficersPage() {
  const { t, formatMoney, formatNumber } = useI18n();
  const list = useApi(() => adminApi.officers(), []);
  const { busy, run } = useAction();
  const [editing, setEditing] = useState(null);
  const blank = { fullName: "", email: "", phone: "", department: "Claims", approvalLimit: 50000, password: "" };
  const fields = editing === "new"
    ? [{ key: "fullName", label: t("common.name") }, { key: "email", label: t("common.email"), type: "email" }, { key: "phone", label: t("auth.mobile") },
      { key: "department", label: t("adm.department") }, { key: "approvalLimit", label: t("adm.approvalLimit"), type: "number" }, { key: "password", label: t("auth.password"), type: "password" }]
    : [{ key: "fullName", label: t("common.name") }, { key: "phone", label: t("auth.mobile") }, { key: "department", label: t("adm.department") },
      { key: "approvalLimit", label: t("adm.approvalLimit"), type: "number" }];
  const save = (form) => {
    const body = { ...form, approvalLimit: Number(form.approvalLimit) };
    return (editing === "new" ? adminApi.createOfficer(body) : adminApi.updateOfficer(editing.id, body)).then(list.reload);
  };
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.officers")} subtitle={t("adm.officersSub")} actions={<Button icon={Plus} onClick={() => setEditing("new")}>{t("adm.addOfficer")}</Button>} />
      <Card flush>
        <DataTable rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={BadgeCheck} columns={[
          { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted mono">{r.officerCode} · {r.email}</div></> },
          { key: "department", header: t("adm.department"), render: (r) => <>{r.department}<div className="text-xs text-muted">{r.phone}</div></> },
          { key: "approvalLimit", header: t("adm.approvalLimit"), align: "right", render: (r) => formatMoney(r.approvalLimit) },
          { key: "openClaims", header: t("off.myOpen"), align: "right", render: (r) => formatNumber(r.openClaims) },
          { key: "decidedClaims", header: t("off.decidedMonth"), align: "right", render: (r) => formatNumber(r.decidedClaims) },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              <Button size="sm" variant="ghost" icon={Pencil} onClick={() => setEditing(r)}>{t("common.edit")}</Button>
              <Button size="sm" variant="ghost" icon={Power} loading={busy} onClick={() => run(() => adminApi.toggleOfficer(r.id), { onSuccess: list.reload })}>{r.status === "Active" ? t("adm.suspend") : t("common.activate")}</Button>
              <Button size="sm" variant="ghost" icon={KeyRound} loading={busy} onClick={() => run(() => adminApi.sendPasswordReset(r.userId))}>{t("adm.sendReset")}</Button>
            </div>
          ) },
        ]} />
      </Card>
      <StaffModal key={editing === "new" ? "new" : editing?.id ?? "closed"} open={!!editing} title={editing === "new" ? t("adm.addOfficer") : t("adm.editOfficer")} fields={fields}
        initial={editing && editing !== "new" ? editing : blank} onClose={() => setEditing(null)} onSave={save} />
    </div>
  );
}

export function CommissionsPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const [status, setStatus] = useState("Pending");
  const [agentId, setAgentId] = useState("");
  const [page, setPage] = useState(1);
  const [paying, setPaying] = useState(false);
  const [reference, setReference] = useState("");
  const pageSize = 20;
  const list = useApi(() => adminApi.commissions({ status, agentId, page, pageSize }), [status, agentId, page]);
  const agents = useApi(() => adminApi.agents({}), []);
  const { busy, run } = useAction();
  const agent = (agents.data || []).find((a) => String(a.id) === agentId);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.commissions")} subtitle={t("adm.commissionsSub")}
        actions={agent && agent.commissionPending > 0 && <Button icon={HandCoins} onClick={() => { setReference(""); setPaying(true); }}>{t("adm.payCommission")} ({formatMoney(agent.commissionPending)})</Button>} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["Pending", "Paid", ""].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Select aria-label={t("common.agent")} value={agentId} onChange={(e) => { setAgentId(e.target.value); setPage(1); }} placeholder={`${t("common.agent")}: ${t("common.all")}`}
            options={(agents.data || []).map((a) => ({ value: String(a.id), label: `${a.fullName} (${a.agentCode})` }))} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Coins} columns={[
          { key: "createdAt", header: t("common.date"), render: (r) => formatDate(r.createdAt) },
          { key: "agentName", header: t("common.agent"), render: (r) => <><div>{r.agentName}</div><div className="text-xs text-muted mono">{r.agentCode}</div></> },
          { key: "policyNumber", header: t("common.policy"), render: (r) => <><span className="mono">{r.policyNumber}</span><div className="text-xs text-muted">{r.customerName}</div></> },
          { key: "premiumAmount", header: t("pol.premium"), align: "right", render: (r) => formatMoney(r.premiumAmount) },
          { key: "ratePercent", header: t("agt.rate"), align: "right", render: (r) => `${r.ratePercent}%` },
          { key: "amount", header: t("agt.commission"), align: "right", render: (r) => <strong>{formatMoney(r.amount)}</strong> },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.payoutReference && <div className="text-xs text-muted mono">{r.payoutReference}</div>}</> },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <Modal open={paying} onClose={() => setPaying(false)} title={t("adm.payCommission")} closeDisabled={busy}
        footer={<><Button variant="outline" onClick={() => setPaying(false)} disabled={busy}>{t("common.cancel")}</Button>
          <Button loading={busy} disabled={reference.trim().length < 4} onClick={() => run(() => adminApi.payAgentCommission(agent.id, reference.trim()), { onSuccess: () => { setPaying(false); list.reload(); agents.reload(); } })}>{t("adm.markPaid")}</Button></>}>
        {agent && (
          <div className="stack">
            <p className="text-muted">{agent.fullName} ({agent.agentCode}) · <strong>{formatMoney(agent.commissionPending)}</strong></p>
            <Input label={t("adm.payoutRef")} value={reference} onChange={(e) => setReference(e.target.value)} autoFocus />
          </div>
        )}
      </Modal>
    </div>
  );
}
