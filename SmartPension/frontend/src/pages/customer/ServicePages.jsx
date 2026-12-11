import { useState } from "react";
import { FileDown, LifeBuoy, Mail, MessageSquarePlus, Phone, Clock3, FileText } from "lucide-react";
import ChatPanel from "../../components/assistant/ChatPanel";
import { catalogApi, complaintApi, statementApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, DataTable, EmptyState, Input, Modal, PageHeader, Select, SkeletonRows, StatCard, StatusBadge, Textarea } from "../../components/ui";
import { COMPLAINT_CATEGORIES, toInputDate } from "../../lib/format";

export function StatementsPage() {
  const { t, formatMoney, formatDate } = useI18n();
  const toast = useToast();
  const today = new Date();
  const [range, setRange] = useState({ from: toInputDate(new Date(today.getFullYear() - 1, today.getMonth(), today.getDate())), to: toInputDate(today) });
  const [applied, setApplied] = useState(range);
  const [busy, setBusy] = useState(false);
  const s = useApi(() => statementApi.get(applied), [applied]);

  const pdf = async () => {
    setBusy(true);
    try { await statementApi.downloadPdf(applied); toast.success(t("stmt.downloaded")); } catch (e) { toast.error(getErrorMessage(e)); } finally { setBusy(false); }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("stmt.title")} subtitle={t("stmt.sub")} actions={<Button icon={FileDown} loading={busy} onClick={pdf}>{t("stmt.pdf")}</Button>} />
      <Card>
        <div className="row" style={{ alignItems: "flex-end", flexWrap: "wrap" }}>
          <Input label={t("common.from")} type="date" value={range.from} onChange={(e) => setRange((r) => ({ ...r, from: e.target.value }))} />
          <Input label={t("common.to")} type="date" value={range.to} onChange={(e) => setRange((r) => ({ ...r, to: e.target.value }))} />
          <Button onClick={() => setApplied({ ...range })}>{t("common.apply")}</Button>
        </div>
      </Card>
      {s.data && (
        <div className="grid grid-2">
          <StatCard label={t("stmt.totalPaid")} value={formatMoney(s.data.totalPaid)} icon={FileText} tone="accent" />
          <StatCard index={1} label={t("stmt.totalReceived")} value={formatMoney(s.data.totalReceived)} icon={FileText} tone="secondary" />
        </div>
      )}
      <Card flush>
        <DataTable loading={s.loading} error={s.error} onRetry={s.reload} rows={(s.data?.lines || []).map((l, i) => ({ ...l, id: i }))} emptyTitle={t("stmt.empty")} columns={[
          { key: "date", header: t("common.date"), render: (r) => formatDate(r.date) },
          { key: "type", header: t("common.type"), render: (r) => t(`stmt.type.${r.type}`) },
          { key: "policyNumber", header: t("common.policy"), render: (r) => <span className="mono text-sm">{r.policyNumber}</span> },
          { key: "description", header: t("common.description") },
          { key: "reference", header: t("common.reference"), render: (r) => <span className="mono text-xs">{r.reference || "—"}</span> },
          { key: "paid", header: t("stmt.paid"), align: "right", render: (r) => (r.paid ? <span className="amount-debit">{formatMoney(r.paid)}</span> : "") },
          { key: "received", header: t("stmt.received"), align: "right", render: (r) => (r.received ? <span className="amount-credit">{formatMoney(r.received)}</span> : "") },
        ]} />
      </Card>
    </div>
  );
}

export function AssistantPage() {
  const { t } = useI18n();
  return (
    <div className="stack-lg">
      <PageHeader title={t("ai.title")} subtitle={t("ai.sub")} />
      <div className="card" style={{ height: "min(680px, calc(100vh - 220px))", overflow: "hidden" }}>
        <ChatPanel />
      </div>
    </div>
  );
}

export function SupportPage() {
  const { t, formatDateTime } = useI18n();
  const toast = useToast();
  const list = useApi(() => complaintApi.list(), []);
  const support = useApi(() => catalogApi.support(), []);
  const [open, setOpen] = useState(false);
  const [form, setForm] = useState({ category: "General", subject: "", message: "" });
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const submit = async (e) => {
    e.preventDefault();
    const v = {};
    if (form.subject.trim().length < 5) v.subject = t("common.required");
    if (form.message.trim().length < 10) v.message = t("common.required");
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true);
    try { await complaintApi.create(form); toast.success(t("sup.sent")); setOpen(false); setForm({ category: "General", subject: "", message: "" }); list.reload(); }
    catch (err) { setErrors(getFieldErrors(err)); toast.error(getErrorMessage(err)); }
    finally { setSaving(false); }
  };

  const care = support.data;
  return (
    <div className="stack-lg">
      <PageHeader title={t("sup.title")} subtitle={t("sup.sub")} actions={<Button icon={MessageSquarePlus} onClick={() => setOpen(true)}>{t("sup.new")}</Button>} />
      {care && (
        <Card title={t("sup.care")}>
          <div className="row" style={{ gap: 24, flexWrap: "wrap" }}>
            {care.phone && <span className="row"><Phone size={18} aria-hidden /> <a href={`tel:${care.phone}`}>{care.phone}</a></span>}
            {care.email && <span className="row"><Mail size={18} aria-hidden /> <a href={`mailto:${care.email}`}>{care.email}</a></span>}
            {care.hours && <span className="row"><Clock3 size={18} aria-hidden /> {care.hours}</span>}
          </div>
        </Card>
      )}
      {!list.data ? <Card><SkeletonRows /></Card> : list.data.length === 0 ? <Card><EmptyState icon={LifeBuoy} title={t("sup.empty")} /></Card> : (
        <div className="stack">
          {list.data.map((c) => (
            <Card key={c.id} title={c.subject} subtitle={`${c.complaintNumber} · ${t(`sup.cat.${c.category}`)} · ${formatDateTime(c.createdAt)}`} actions={<StatusBadge status={c.status} />}>
              <p style={{ whiteSpace: "pre-wrap" }}>{c.message}</p>
              {c.adminResponse && <Alert tone="info" title={t("sup.response")}>{c.adminResponse}<div className="text-xs text-muted">{formatDateTime(c.respondedAt)}</div></Alert>}
            </Card>
          ))}
        </div>
      )}
      <Modal open={open} onClose={() => setOpen(false)} title={t("sup.new")} closeDisabled={saving}
        footer={<><Button variant="outline" onClick={() => setOpen(false)} disabled={saving}>{t("common.cancel")}</Button><Button type="submit" form="sup-form" loading={saving}>{t("common.submit")}</Button></>}>
        <form id="sup-form" className="stack" onSubmit={submit} noValidate>
          <Select label={t("sup.category")} value={form.category} onChange={set("category")} options={COMPLAINT_CATEGORIES.map((c) => ({ value: c, label: t(`sup.cat.${c}`) }))} />
          <Input label={t("sup.subject")} required maxLength={150} value={form.subject} onChange={set("subject")} error={errors.subject} />
          <Textarea label={t("sup.message")} required rows={5} maxLength={2000} value={form.message} onChange={set("message")} error={errors.message} />
        </form>
      </Modal>
    </div>
  );
}
