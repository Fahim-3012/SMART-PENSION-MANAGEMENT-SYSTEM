import { useState } from "react";
import { History, Landmark, Pencil, Plus, Star, Trash2 } from "lucide-react";
import { bankApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Badge, Button, Card, ConfirmDialog, DataTable, EmptyState, ErrorState, Input, Modal, PageHeader, SkeletonCards, StatusBadge } from "../../components/ui";
import { matches, patterns, required, validate } from "../../lib/validators";

const blank = { bankName: "", branchName: "", accountHolderName: "", accountNumber: "", routingNumber: "" };

export function BankHistoryModal({ accountId, onClose, load }) {
  const { t, formatDateTime } = useI18n();
  const history = useApi(() => (accountId ? load(accountId) : Promise.resolve(null)), [accountId]);
  return (
    <Modal open={!!accountId} onClose={onClose} title={t("bank.history")}>
      <DataTable loading={history.loading} rows={history.data} error={history.error} columns={[
        { key: "action", header: t("adm.action") },
        { key: "statusAfter", header: t("common.status"), render: (r) => <StatusBadge status={r.statusAfter} /> },
        { key: "actorName", header: t("adm.user"), render: (r) => r.actorName || "—" },
        { key: "note", header: t("common.note"), render: (r) => r.note || "—" },
        { key: "createdAt", header: t("common.date"), render: (r) => formatDateTime(r.createdAt) },
      ]} />
    </Modal>
  );
}

export default function BankAccountsPage() {
  const { t, formatDate } = useI18n();
  const { user } = useAuth();
  const toast = useToast();
  const list = useApi(() => bankApi.list(), []);
  const { busy, run } = useAction();
  const [editing, setEditing] = useState(null); // null | "new" | account
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const [removing, setRemoving] = useState(null);
  const [historyOf, setHistoryOf] = useState(null);

  const open = (acc) => {
    setEditing(acc || "new");
    setForm(acc ? { bankName: acc.bankName, branchName: acc.branchName, accountHolderName: acc.accountHolderName, accountNumber: "", routingNumber: acc.routingNumber || "" }
      : { ...blank, accountHolderName: user?.fullName || "" });
    setErrors({});
  };
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const save = async (e) => {
    e.preventDefault();
    const v = validate(form, {
      bankName: [required(t("common.required"))], branchName: [required(t("common.required"))], accountHolderName: [required(t("common.required"))],
      accountNumber: [required(t("common.required")), matches(patterns.account, "Account number must be 8–20 digits.")],
      routingNumber: [required(t("common.required")), matches(patterns.routing, "Routing number must be 9 digits.")],
    });
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true);
    try {
      if (editing === "new") { await bankApi.create(form); toast.success(t("bank.added")); }
      else { await bankApi.update(editing.id, form); toast.success(t("bank.updated")); }
      setEditing(null);
      list.reload();
    } catch (err) { setErrors(getFieldErrors(err)); toast.error(getErrorMessage(err)); }
    finally { setSaving(false); }
  };

  const accounts = list.data || [];
  return (
    <div className="stack-lg">
      <PageHeader title={t("bank.title")} subtitle={t("bank.sub")}
        actions={<Button icon={Plus} onClick={() => open(null)} disabled={accounts.length >= 3}>{t("bank.add")}</Button>} />
      {list.error ? <Card><ErrorState error={list.error} onRetry={list.reload} /></Card> : !list.data ? <SkeletonCards count={3} /> :
        accounts.length === 0 ? <Card><EmptyState icon={Landmark} title={t("bank.empty")} message={t("bank.emptyMsg")} action={<Button icon={Plus} onClick={() => open(null)}>{t("bank.add")}</Button>} /></Card> : (
          <div className="grid grid-3">
            {accounts.map((a) => (
              <Card key={a.id} title={a.bankName} subtitle={a.branchName} actions={<StatusBadge status={a.status} />}>
                <div className="stack-sm">
                  <div className="mono text-lg">{a.accountNumber}</div>
                  <div className="text-sm">{a.accountHolderName} · {t("bank.routing")}: <span className="mono">{a.routingNumber}</span></div>
                  {a.isPrimary && <Badge tone="accent"><Star size={12} aria-hidden /> {t("bank.primary")}</Badge>}
                  {a.verifiedAt && <div className="text-xs text-muted">{t("bank.verifiedOn", { date: formatDate(a.verifiedAt) })}</div>}
                  {a.rejectionReason && <Alert tone="danger">{a.rejectionReason}</Alert>}
                  <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
                    {!a.isPrimary && a.status !== "Rejected" && <Button size="sm" variant="outline" icon={Star} loading={busy}
                      onClick={() => run(() => bankApi.setPrimary(a.id), { success: t("bank.primarySet"), onSuccess: list.reload })}>{t("bank.makePrimary")}</Button>}
                    <Button size="sm" variant="ghost" icon={Pencil} onClick={() => open(a)}>{t("common.edit")}</Button>
                    <Button size="sm" variant="ghost" icon={History} onClick={() => setHistoryOf(a.id)}>{t("common.history")}</Button>
                    <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setRemoving(a)}>{t("common.remove")}</Button>
                  </div>
                </div>
              </Card>
            ))}
          </div>
        )}
      <p className="text-sm text-muted">{t("bank.limit")}</p>

      <Modal open={!!editing} onClose={() => setEditing(null)} title={editing === "new" ? t("bank.add") : t("bank.edit")} closeDisabled={saving}
        footer={<><Button variant="outline" onClick={() => setEditing(null)} disabled={saving}>{t("common.cancel")}</Button><Button type="submit" form="bank-form" loading={saving}>{t("common.save")}</Button></>}>
        <form id="bank-form" className="stack" onSubmit={save} noValidate>
          {editing !== "new" && <Alert tone="warning">{t("bank.editNote")}</Alert>}
          <div className="form-grid">
            <Input label={t("bank.bankName")} required value={form.bankName} onChange={set("bankName")} error={errors.bankName} />
            <Input label={t("bank.branch")} required value={form.branchName} onChange={set("branchName")} error={errors.branchName} />
            <Input label={t("bank.holder")} required value={form.accountHolderName} onChange={set("accountHolderName")} error={errors.accountHolderName} hint={t("bank.holderHint")} />
            <Input label={t("bank.number")} required inputMode="numeric" value={form.accountNumber} onChange={set("accountNumber")} error={errors.accountNumber} />
            <Input label={t("bank.routing")} required inputMode="numeric" value={form.routingNumber} onChange={set("routingNumber")} error={errors.routingNumber} />
          </div>
        </form>
      </Modal>
      <ConfirmDialog open={!!removing} title={t("bank.removeConfirm")} message={t("bank.removeMsg")} tone="danger" loading={busy}
        onCancel={() => setRemoving(null)} onConfirm={() => run(() => bankApi.remove(removing.id), { success: t("bank.removed"), onSuccess: () => { setRemoving(null); list.reload(); } })} />
      <BankHistoryModal accountId={historyOf} onClose={() => setHistoryOf(null)} load={bankApi.history} />
    </div>
  );
}
