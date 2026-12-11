import { useRef, useState } from "react";
import { FileText, HeartHandshake, Pencil, Plus, Trash2, Upload } from "lucide-react";
import { nomineeApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, Checkbox, ConfirmDialog, DataTable, Input, Modal, PageHeader, Select, StatusBadge } from "../../components/ui";
import { matches, patterns, required, validate } from "../../lib/validators";
import { openBlob, RELATIONSHIPS, toInputDate } from "../../lib/format";

const blank = { fullName: "", relationship: "", nidNumber: "", phone: "", dateOfBirth: "", sharePercentage: "" };

export default function NomineesPage() {
  const { t, formatDate, formatNumber } = useI18n();
  const toast = useToast();
  const [showHistory, setShowHistory] = useState(false);
  const list = useApi(() => nomineeApi.list(showHistory), [showHistory]);
  const { busy, run } = useAction();
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(blank);
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const [removing, setRemoving] = useState(null);
  const fileRef = useRef(null);
  const [uploadFor, setUploadFor] = useState(null);

  const current = (list.data || []).filter((n) => !n.isDeleted);
  const total = current.reduce((s, n) => s + n.sharePercentage, 0);
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };
  const open = (n) => {
    setEditing(n || "new");
    setForm(n ? { fullName: n.fullName, relationship: n.relationship, nidNumber: "", phone: n.phone || "", dateOfBirth: n.dateOfBirth ? toInputDate(n.dateOfBirth) : "", sharePercentage: String(n.sharePercentage) } : { ...blank, sharePercentage: String(Math.max(0, 100 - total)) });
    setErrors({});
  };

  const save = async (e) => {
    e.preventDefault();
    const v = validate(form, {
      fullName: [required(t("common.required"))], relationship: [required(t("common.required"))],
      nidNumber: [matches(patterns.nid, t("auth.nidHint"))], phone: [matches(patterns.phone, "Enter a valid Bangladeshi mobile number.")],
      sharePercentage: [[(x) => Number(x) > 0 && Number(x) <= 100, "1–100"]],
    });
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true);
    const body = { ...form, sharePercentage: Number(form.sharePercentage), nidNumber: form.nidNumber || null, phone: form.phone || null, dateOfBirth: form.dateOfBirth || null };
    try {
      if (editing === "new") await nomineeApi.create(body); else await nomineeApi.update(editing.id, body);
      toast.success(t("nom.saved"));
      setEditing(null);
      list.reload();
    } catch (err) { setErrors(getFieldErrors(err)); toast.error(getErrorMessage(err)); }
    finally { setSaving(false); }
  };

  const onFile = async (e) => {
    const file = e.target.files?.[0];
    e.target.value = "";
    if (!file || !uploadFor) return;
    await run(() => nomineeApi.uploadDocument(uploadFor, file), { success: t("common.uploaded"), onSuccess: list.reload });
    setUploadFor(null);
  };

  const columns = [
    { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div>{r.isDeleted && <div className="text-xs text-muted">{t("nom.removedOn", { date: formatDate(r.deletedAt) })}</div>}</> },
    { key: "relationship", header: t("nom.relationship"), render: (r) => t(`nom.rel.${r.relationship}`) === `nom.rel.${r.relationship}` ? r.relationship : t(`nom.rel.${r.relationship}`) },
    { key: "sharePercentage", header: t("nom.share"), align: "right", render: (r) => `${formatNumber(r.sharePercentage)}%` },
    { key: "nidNumber", header: t("nom.nid"), render: (r) => <span className="mono">{r.nidNumber || "—"}</span> },
    { key: "dateOfBirth", header: t("nom.dob"), render: (r) => formatDate(r.dateOfBirth) },
    { key: "status", header: t("common.status"), render: (r) => <>{r.isDeleted ? <StatusBadge status="Cancelled" /> : <StatusBadge status={r.status} />}{r.reviewNote && <div className="text-xs text-muted">{r.reviewNote}</div>}</> },
    { key: "actions", header: t("common.actions"), render: (r) => !r.isDeleted && (
      <div className="row" style={{ gap: 6 }}>
        <Button size="sm" variant="ghost" icon={Pencil} onClick={() => open(r)}>{t("common.edit")}</Button>
        {r.hasDocument
          ? <Button size="sm" variant="ghost" icon={FileText} onClick={() => openBlob(() => nomineeApi.documentUrl(r.id)).catch((e) => toast.error(getErrorMessage(e)))}>{t("common.view")}</Button>
          : <Button size="sm" variant="ghost" icon={Upload} onClick={() => { setUploadFor(r.id); fileRef.current?.click(); }}>{t("nom.uploadDoc")}</Button>}
        <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setRemoving(r)}>{t("common.remove")}</Button>
      </div>
    ) },
  ];

  return (
    <div className="stack-lg">
      <PageHeader title={t("nom.title")} subtitle={t("nom.sub")} actions={<Button icon={Plus} onClick={() => open(null)} disabled={total >= 100}>{t("nom.add")}</Button>} />
      <Card>
        <div className="row-between">
          <div>
            <div className="stat-card__label">{t("nom.totalShare")}</div>
            <div className="stat-card__value">{formatNumber(total)}%</div>
          </div>
          {total < 100 && <span className="text-muted">{t("nom.remaining", { value: formatNumber(100 - total) })}</span>}
        </div>
        <div className="progress mt-2" role="progressbar" aria-valuenow={total} aria-valuemin={0} aria-valuemax={100}><span style={{ width: `${Math.min(100, total)}%` }} /></div>
      </Card>
      {current.length > 0 && total !== 100 && <Alert tone="warning">{t("nom.sub")}</Alert>}
      <Card flush>
        <div className="toolbar"><Checkbox label={t("nom.showHistory")} checked={showHistory} onChange={setShowHistory} /></div>
        <DataTable columns={columns} rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload}
          emptyIcon={HeartHandshake} emptyTitle={t("nom.empty")} emptyMessage={t("nom.emptyMsg")} />
      </Card>
      <input ref={fileRef} type="file" hidden accept="application/pdf,image/jpeg,image/png,image/webp" onChange={onFile} />

      <Modal open={!!editing} onClose={() => setEditing(null)} title={editing === "new" ? t("nom.add") : t("nom.edit")} closeDisabled={saving}
        footer={<><Button variant="outline" onClick={() => setEditing(null)} disabled={saving}>{t("common.cancel")}</Button><Button type="submit" form="nom-form" loading={saving}>{t("common.save")}</Button></>}>
        <form id="nom-form" className="form-grid" onSubmit={save} noValidate>
          <Input label={t("common.name")} required value={form.fullName} onChange={set("fullName")} error={errors.fullName} />
          <Select label={t("nom.relationship")} required value={form.relationship} onChange={set("relationship")} error={errors.relationship} placeholder={t("auth.select")}
            options={RELATIONSHIPS.map((r) => ({ value: r, label: t(`nom.rel.${r}`) }))} />
          <Input label={t("nom.share")} type="number" min="1" max="100" required value={form.sharePercentage} onChange={set("sharePercentage")} error={errors.sharePercentage} />
          <Input label={t("nom.dob")} type="date" value={form.dateOfBirth} onChange={set("dateOfBirth")} />
          <Input label={t("nom.nid")} inputMode="numeric" value={form.nidNumber} onChange={set("nidNumber")} error={errors.nidNumber}
            hint={editing && editing !== "new" && editing.nidNumber ? t("nom.nidKeep", { value: editing.nidNumber }) : t("common.optional")} />
          <Input label={t("common.phone")} type="tel" value={form.phone} onChange={set("phone")} error={errors.phone} />
        </form>
      </Modal>
      <ConfirmDialog open={!!removing} title={removing ? t("nom.removeConfirm", { name: removing.fullName }) : ""} message={t("nom.removeMsg")} tone="danger" loading={busy}
        onCancel={() => setRemoving(null)} onConfirm={() => run(() => nomineeApi.remove(removing.id), { success: t("nom.removed"), onSuccess: () => { setRemoving(null); list.reload(); } })} />
    </div>
  );
}
