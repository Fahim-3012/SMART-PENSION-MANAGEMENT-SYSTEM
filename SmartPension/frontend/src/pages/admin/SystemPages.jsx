import { useEffect, useMemo, useState } from "react";
import { Save, ScrollText, ShieldCheck, UserPlus } from "lucide-react";
import { adminApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Badge, Button, Card, Checkbox, DataTable, ErrorState, Input, Modal, PageHeader, Pagination, PasswordInput, Select, SkeletonRows } from "../../components/ui";
import { ReportView } from "../../components/insurance/Widgets";

export function ReportsPage() {
  const { t } = useI18n();
  const types = useApi(() => adminApi.reportTypes(), []);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.reports")} subtitle={t("adm.reportsSub")} />
      {types.error ? <Card><ErrorState error={types.error} onRetry={types.reload} /></Card> : !types.data ? <Card><SkeletonRows /></Card> : (
        <ReportView api={adminApi} types={types.data} />
      )}
    </div>
  );
}

export function AuditLogsPage() {
  const { t, formatDateTime } = useI18n();
  const [action, setAction] = useState("");
  const [search, setSearch] = useState("");
  const [range, setRange] = useState({ from: "", to: "" });
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 25;
  const list = useApi(() => adminApi.auditLogs({ action, search: q, page, pageSize, ...range }), [action, q, page, range]);
  const actions = useApi(() => adminApi.auditActions(), []);
  const prefixes = useMemo(() => [...new Set((actions.data || []).map((a) => a.split(".")[0]))].sort(), [actions.data]);
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.audit")} subtitle={t("adm.auditSub")} />
      <Card flush>
        <div className="toolbar">
          <Select aria-label={t("adm.action")} value={action} onChange={(e) => { setAction(e.target.value); setPage(1); }} placeholder={`${t("adm.action")}: ${t("common.all")}`}
            options={[...prefixes.map((p) => ({ value: `${p}.`, label: `${p}.*` })), ...(actions.data || []).map((a) => ({ value: a, label: a }))]} />
          <Input type="date" aria-label={t("common.from")} value={range.from} onChange={(e) => { setRange((r) => ({ ...r, from: e.target.value })); setPage(1); }} />
          <Input type="date" aria-label={t("common.to")} value={range.to} onChange={(e) => { setRange((r) => ({ ...r, to: e.target.value })); setPage(1); }} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={ScrollText} columns={[
          { key: "createdAt", header: t("common.date"), render: (r) => <span className="nowrap">{formatDateTime(r.createdAt)}</span> },
          { key: "userEmail", header: t("adm.user"), render: (r) => <><div>{r.userEmail || "system"}</div>{r.userRole && <div className="text-xs text-muted">{t(`role.${r.userRole}`)}</div>}</> },
          { key: "action", header: t("adm.action"), render: (r) => <Badge tone={r.action.includes("Reject") || r.action.includes("Fail") || r.action.includes("Lock") ? "danger" : r.action.includes("Approv") || r.action.includes("Verif") || r.action.includes("Paid") ? "success" : "neutral"}>{r.action}</Badge> },
          { key: "entity", header: t("adm.entity"), render: (r) => <span className="text-sm">{r.entityType}{r.entityId ? ` #${r.entityId}` : ""}</span> },
          { key: "details", header: t("common.details"), render: (r) => <span className="text-sm" style={{ wordBreak: "break-word" }}>{r.details || "—"}</span> },
          { key: "ipAddress", header: t("adm.ip"), render: (r) => <span className="mono text-xs">{r.ipAddress || "—"}</span> },
        ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
    </div>
  );
}

export function SettingsPage() {
  const { t, formatDateTime } = useI18n();
  const { isSuperAdmin } = useAuth();
  const toast = useToast();
  const { data, loading, error, reload, setData } = useApi(() => adminApi.settings(), []);
  const [values, setValues] = useState({});
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);

  useEffect(() => { if (data) setValues(Object.fromEntries(data.map((s) => [s.key, s.value]))); }, [data]);
  const groups = useMemo(() => {
    const g = {};
    for (const s of data || []) (g[s.group] ||= []).push(s);
    return Object.entries(g);
  }, [data]);

  const save = async (e) => {
    e.preventDefault();
    setSaving(true);
    setErrors({});
    try { setData(await adminApi.updateSettings(values)); toast.success(t("adm.settingsSaved")); }
    catch (err) {
      const raw = err?.response?.data?.errors || {};
      setErrors(Object.fromEntries(Object.entries(raw).map(([k, v]) => [k, v[0]])));
      if (!Object.keys(getFieldErrors(err)).length) toast.error(getErrorMessage(err));
    } finally { setSaving(false); }
  };

  const isBool = (v) => v === "true" || v === "false";
  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.settings")} />
      {!isSuperAdmin && <Alert tone="info">{t("adm.superOnly")}</Alert>}
      {error ? <Card><ErrorState error={error} onRetry={reload} /></Card> : loading && !data ? <Card><SkeletonRows rows={6} cols={2} /></Card> : (
        <form className="stack-lg" onSubmit={save} noValidate>
          {groups.map(([group, items]) => (
            <Card key={group} title={group}>
              <div className="form-grid">
                {items.map((s) => {
                  const label = s.key.replace(/([A-Z])/g, " $1").trim();
                  const hint = `${s.description || ""} · ${formatDateTime(s.updatedAt)}`;
                  return isBool(s.value) ? (
                    <div key={s.key} className="field">
                      <Checkbox label={label} checked={values[s.key] === "true"} onChange={(v) => isSuperAdmin && setValues((x) => ({ ...x, [s.key]: v ? "true" : "false" }))} error={errors[s.key]} />
                      <span className="field__hint">{hint}</span>
                    </div>
                  ) : (
                    <Input key={s.key} label={label} hint={hint} value={values[s.key] ?? ""} disabled={!isSuperAdmin} error={errors[s.key]}
                      onChange={(e) => setValues((v) => ({ ...v, [s.key]: e.target.value }))} />
                  );
                })}
              </div>
            </Card>
          ))}
          {isSuperAdmin && <Button type="submit" icon={Save} loading={saving} style={{ alignSelf: "flex-start" }}>{t("common.save")}</Button>}
        </form>
      )}
    </div>
  );
}

export function AdminUsersPage() {
  const { t, formatDateTime } = useI18n();
  const { user } = useAuth();
  const toast = useToast();
  const list = useApi(() => adminApi.users(), []);
  const { busy, run } = useAction();
  const [open, setOpen] = useState(false);
  const blank = { fullName: "", email: "", password: "", role: "Admin" };
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);

  const create = async () => {
    setSaving(true);
    try { await adminApi.createUser(form); toast.success(t("adm.adminCreated")); setOpen(false); setForm(blank); list.reload(); }
    catch (e) { setErrors(getFieldErrors(e)); toast.error(getErrorMessage(e)); }
    finally { setSaving(false); }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.users")} subtitle={t("adm.usersSub")} actions={<Button icon={UserPlus} onClick={() => { setErrors({}); setOpen(true); }}>{t("adm.addAdmin")}</Button>} />
      <Card flush>
        <DataTable rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={ShieldCheck} columns={[
          { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted">{r.email}</div></> },
          { key: "roles", header: t("adm.role"), render: (r) => <Badge tone={r.roles.includes("SuperAdmin") ? "accent" : "info"}>{t(`role.${r.roles.includes("SuperAdmin") ? "SuperAdmin" : "Admin"}`)}</Badge> },
          { key: "isActive", header: t("common.status"), render: (r) => <Badge tone={r.isActive ? "success" : "neutral"}>{r.isActive ? t("common.active") : t("common.inactive")}</Badge> },
          { key: "lastLoginAt", header: t("adm.lastLogin"), render: (r) => formatDateTime(r.lastLoginAt) },
          { key: "actions", header: t("common.actions"), render: (r) => r.id !== user?.id && (
            <div className="row" style={{ gap: 6 }}>
              <Button size="sm" variant="ghost" loading={busy} onClick={() => run(() => adminApi.changeRole(r.id, r.roles.includes("SuperAdmin") ? "Admin" : "SuperAdmin"), { onSuccess: list.reload })}>
                {r.roles.includes("SuperAdmin") ? t("adm.makeAdmin") : t("adm.makeSuper")}
              </Button>
              <Button size="sm" variant="ghost" loading={busy} onClick={() => run(() => adminApi.toggleUser(r.id), { onSuccess: list.reload })}>{r.isActive ? t("common.deactivate") : t("common.activate")}</Button>
            </div>
          ) },
        ]} />
      </Card>
      <Modal open={open} onClose={() => setOpen(false)} title={t("adm.addAdmin")} closeDisabled={saving}
        footer={<><Button variant="outline" onClick={() => setOpen(false)} disabled={saving}>{t("common.cancel")}</Button><Button loading={saving} onClick={create}>{t("common.save")}</Button></>}>
        <div className="stack">
          <Input label={t("common.name")} value={form.fullName} onChange={(e) => setForm((f) => ({ ...f, fullName: e.target.value }))} error={errors.fullName} />
          <Input label={t("common.email")} type="email" value={form.email} onChange={(e) => setForm((f) => ({ ...f, email: e.target.value }))} error={errors.email} />
          <PasswordInput label={t("auth.password")} value={form.password} onChange={(e) => setForm((f) => ({ ...f, password: e.target.value }))} error={errors.password} hint={t("auth.passwordHint")} autoComplete="new-password" />
          <Select label={t("adm.role")} value={form.role} onChange={(e) => setForm((f) => ({ ...f, role: e.target.value }))}
            options={[{ value: "Admin", label: t("role.Admin") }, { value: "SuperAdmin", label: t("role.SuperAdmin") }]} />
        </div>
      </Modal>
    </div>
  );
}
