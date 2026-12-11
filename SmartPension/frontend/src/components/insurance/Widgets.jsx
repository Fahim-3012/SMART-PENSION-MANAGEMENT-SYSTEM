import { useEffect, useMemo, useRef, useState } from "react";
import { CheckCircle2, CreditCard, Download, FileDown, FileText, FileUp, Image as ImageIcon, Paperclip, Smartphone } from "lucide-react";
import { getErrorMessage } from "../../api/client";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { useApi } from "../../hooks/useApi";
import { fileSize, ONLINE_METHODS, openBlob, toInputDate, typeIcon } from "../../lib/format";
import { Alert, Badge, Button, Card, DataTable, EmptyState, ErrorState, Input, Modal, Select, SkeletonRows, Timeline } from "../ui";
import { GroupedBarChart } from "../charts/Charts";

/** Round icon for an insurance type. */
export function TypeIcon({ icon, size = 20, tone = "secondary" }) {
  const Icon = typeIcon(icon);
  return (
    <span className={`stat-card__icon stat-card__icon--${tone}`} style={{ width: size * 2, height: size * 2, flexShrink: 0 }} aria-hidden>
      <Icon size={size} />
    </span>
  );
}

/** Definition list from [label, value] pairs (falsy values are skipped). */
export function Facts({ items }) {
  return (
    <dl className="dl">
      {items.filter(Boolean).map(([k, v]) => (
        <div key={k} style={{ display: "contents" }}>
          <dt>{k}</dt><dd>{v ?? "—"}</dd>
        </div>
      ))}
    </dl>
  );
}

/** List of uploaded documents; clicking opens the file in a new tab. */
export function DocumentList({ docs, getUrl }) {
  const { t, formatDateTime } = useI18n();
  const toast = useToast();
  if (!docs?.length) return <p className="text-muted text-sm">{t("common.noDocuments")}</p>;
  const open = async (d) => {
    try { await openBlob(() => getUrl(d.id)); } catch (e) { toast.error(getErrorMessage(e)); }
  };
  return (
    <ul className="stack-sm" style={{ listStyle: "none", padding: 0, margin: 0 }}>
      {docs.map((d) => {
        const Icon = d.contentType === "application/pdf" ? FileText : ImageIcon;
        return (
          <li key={d.id} className="row-between" style={{ border: "1px solid var(--c-border)", borderRadius: 10, padding: "8px 12px" }}>
            <span className="row" style={{ gap: 10, minWidth: 0 }}>
              <Icon size={18} aria-hidden />
              <span style={{ minWidth: 0 }}>
                <span className="fw-600" style={{ display: "block", overflow: "hidden", textOverflow: "ellipsis", whiteSpace: "nowrap" }}>{d.fileName}</span>
                <span className="text-xs text-muted">{d.documentType} · {fileSize(d.sizeBytes)} · {formatDateTime(d.uploadedAt)}</span>
              </span>
            </span>
            <Button size="sm" variant="outline" onClick={() => open(d)}>{t("common.open")}</Button>
          </li>
        );
      })}
    </ul>
  );
}

/** Picks up to 5 files with a document type and uploads them. */
export function DocumentUpload({ types, onUpload, disabled }) {
  const { t } = useI18n();
  const toast = useToast();
  const ref = useRef(null);
  const [files, setFiles] = useState([]);
  const [kind, setKind] = useState(types[0]);
  const [busy, setBusy] = useState(false);

  const pick = (e) => {
    const list = Array.from(e.target.files || []).slice(0, 5);
    const big = list.find((f) => f.size > 5 * 1024 * 1024);
    if (big) { toast.error(`${big.name}: max 5 MB`); return; }
    setFiles(list);
  };
  const upload = async () => {
    if (!files.length) return;
    setBusy(true);
    try {
      await onUpload(files, kind);
      toast.success(t("common.uploaded"));
      setFiles([]);
      if (ref.current) ref.current.value = "";
    } catch (e) { toast.error(getErrorMessage(e)); }
    finally { setBusy(false); }
  };

  return (
    <div className="stack-sm">
      <div className="form-grid">
        <Select label={t("common.documentType")} value={kind} onChange={(e) => setKind(e.target.value)} options={types.map((x) => ({ value: x, label: x }))} />
        <div className="field">
          <span className="field__label">{t("common.files")}</span>
          <div className="row">
            <Button variant="outline" icon={Paperclip} onClick={() => ref.current?.click()} disabled={disabled}>{t("common.chooseFiles")}</Button>
            <span className="text-sm text-muted">{files.length ? files.map((f) => f.name).join(", ") : t("common.noFile")}</span>
          </div>
          <input ref={ref} type="file" hidden multiple accept="application/pdf,image/jpeg,image/png,image/webp" onChange={pick} />
          <span className="field__hint">{t("common.fileHint")}</span>
        </div>
      </div>
      <Button icon={FileUp} onClick={upload} loading={busy} disabled={!files.length || disabled} style={{ alignSelf: "flex-start" }}>
        {t("common.upload")}
      </Button>
    </div>
  );
}

/** Sandbox checkout for one premium instalment. */
export function PayPremiumModal({ premium, onClose, onPaid, pay }) {
  const { t, formatMoney } = useI18n();
  const [method, setMethod] = useState("BKash");
  const [account, setAccount] = useState("");
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [result, setResult] = useState(null);

  useEffect(() => { if (premium) { setMethod("BKash"); setAccount(""); setError(""); setResult(null); } }, [premium]);

  const submit = async (e) => {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      const res = await pay(premium.id, { method, account: account.replace(/\s/g, "") });
      setResult(res);
      onPaid?.(res);
    } catch (err) { setError(getErrorMessage(err)); }
    finally { setBusy(false); }
  };

  const isCard = method === "Card";
  return (
    <Modal open={!!premium} onClose={onClose} title={t("prem.payTitle")} closeDisabled={busy}
      footer={result ? <Button onClick={onClose}>{t("common.close")}</Button> : (
        <>
          <Button variant="outline" onClick={onClose} disabled={busy}>{t("common.cancel")}</Button>
          <Button type="submit" form="pay-form" loading={busy}>{t("prem.payBtn", { amount: formatMoney(premium?.amountDue) })}</Button>
        </>
      )}>
      {premium && (result ? (
        <div className="stack text-center" style={{ alignItems: "center" }}>
          <CheckCircle2 size={48} color="var(--c-success)" aria-hidden />
          <h2>{t("prem.success")}</h2>
          <p className="text-muted">{result.message}</p>
          <Badge tone="success">{t(`status.${result.policyStatus}`)}</Badge>
        </div>
      ) : (
        <form id="pay-form" className="stack" onSubmit={submit} noValidate>
          <div className="card" style={{ padding: 12, background: "var(--c-bg)" }}>
            <div className="row-between"><span className="text-muted">{premium.policyNumber} · {t("pol.inst")} {premium.installmentNumber}</span><strong>{formatMoney(premium.amount)}</strong></div>
            {premium.lateFee > 0 && <div className="row-between text-sm"><span className="text-muted">{t("pol.lateFee")}</span><span>{formatMoney(premium.lateFee)}</span></div>}
            <div className="row-between mt-2"><span className="fw-600">{t("pol.amountDue")}</span><strong className="text-lg">{formatMoney(premium.amountDue)}</strong></div>
          </div>
          <div className="segmented" role="group" aria-label={t("prem.method")} style={{ flexWrap: "wrap" }}>
            {ONLINE_METHODS.map((m) => (
              <button key={m} type="button" aria-pressed={method === m} onClick={() => { setMethod(m); setAccount(""); }}>
                {m === "Card" ? <CreditCard size={16} aria-hidden /> : <Smartphone size={16} aria-hidden />} {t(`method.${m}`)}
              </button>
            ))}
          </div>
          <Input label={isCard ? t("prem.cardNo") : t("prem.walletNo")} inputMode="numeric" required value={account}
            placeholder={isCard ? "4242 4242 4242 4242" : "01XXXXXXXXX"} onChange={(e) => setAccount(e.target.value)} autoFocus />
          {error && <Alert tone="danger">{error}</Alert>}
          <Alert tone="demo" title={t("common.sandbox")}>{t("prem.sandboxNote")}</Alert>
        </form>
      ))}
    </Modal>
  );
}

/** Claim progress as a vertical timeline. */
export function ClaimTimeline({ claim, detail }) {
  const { t, formatDateTime, formatMoney } = useI18n();
  const s = claim.status;
  const reviewed = ["UnderReview", "Recommended", "Approved", "Rejected", "Paid"].includes(s);
  const items = [{ title: t("clm.tlSubmitted"), time: formatDateTime(claim.submittedAt), state: "done" }];
  if (s === "Withdrawn") items.push({ title: t("clm.tlWithdrawn"), state: "failed" });
  else {
    items.push({ title: t("clm.tlReview"), time: detail?.reviewStartedAt ? formatDateTime(detail.reviewStartedAt) : undefined,
      description: claim.assignedOfficerName || undefined, state: s === "Submitted" ? "pending" : s === "UnderReview" ? "current" : "done" });
    if (s === "Recommended" || detail?.recommendedAt)
      items.push({ title: t("clm.tlRecommended"), time: detail?.recommendedAt ? formatDateTime(detail.recommendedAt) : undefined, state: s === "Recommended" ? "current" : "done" });
    if (s === "Rejected") items.push({ title: t("clm.tlRejected"), time: formatDateTime(claim.decidedAt), description: detail?.decisionReason, state: "failed" });
    else {
      items.push({ title: t("clm.tlApproved"), time: claim.decidedAt ? formatDateTime(claim.decidedAt) : undefined,
        description: claim.approvedAmount != null ? formatMoney(claim.approvedAmount) : undefined,
        state: ["Approved", "Paid"].includes(s) ? "done" : reviewed ? "pending" : "pending" });
      items.push({ title: t("clm.tlPaid"), time: detail?.paidAt ? formatDateTime(detail.paidAt) : undefined,
        description: detail?.payment?.reference || undefined, state: s === "Paid" ? "done" : s === "Approved" ? "current" : "pending" });
    }
  }
  return <Timeline items={items} />;
}

/** Shows how the payable claim amount is worked out. */
export function ClaimCalculation({ calc }) {
  const { t, formatMoney } = useI18n();
  if (!calc) return null;
  return (
    <Facts items={[
      [t("clm.calcClaimed"), formatMoney(calc.claimAmount)],
      [t("clm.calcRemaining"), formatMoney(calc.remainingCoverage)],
      [t("clm.calcEligible"), formatMoney(calc.eligibleAmount)],
      [t("clm.calcPct", { pct: calc.coveragePercent }), formatMoney(calc.coveredAmount)],
      [t("clm.calcDeductible"), `− ${formatMoney(calc.deductible)}`],
      [t("clm.calcPayable"), <strong key="p">{formatMoney(calc.payable)}</strong>],
    ]} />
  );
}

/**
 * Report screen shared by admin, agent and officer: type picker, date range, totals, chart, table and PDF/CSV export.
 * api: { report(type, params), reportPdf(type, params), reportCsv(type, params) }
 */
export function ReportView({ types, api }) {
  const { t, formatMoney, formatNumber, formatDate, formatDateTime } = useI18n();
  const toast = useToast();
  const today = new Date();
  const [type, setType] = useState(types[0].type);
  const [range, setRange] = useState({ from: toInputDate(new Date(today.getFullYear(), today.getMonth() - 11, 1)), to: toInputDate(today) });
  const [applied, setApplied] = useState(range);
  const [busy, setBusy] = useState("");
  const report = useApi(() => api.report(type, applied), [type, applied]);
  const r = report.data;

  const fmt = (v, kind) => {
    if (v === null || v === undefined || v === "") return "—";
    if (kind === "money") return formatMoney(v);
    if (kind === "number") return formatNumber(v);
    if (kind === "date") return formatDate(v);
    if (kind === "datetime") return formatDateTime(v);
    if (kind === "status") return <Badge tone="neutral">{t(`status.${v}`) === `status.${v}` ? v : t(`status.${v}`)}</Badge>;
    return String(v);
  };
  const columns = useMemo(() => (r?.columns || []).map((c) => ({
    key: c.key, header: c.label, align: c.kind === "money" || c.kind === "number" ? "right" : undefined,
    render: (row) => fmt(row[c.key], c.kind), sortable: true, sortValue: (row) => row[c.key],
  // eslint-disable-next-line react-hooks/exhaustive-deps
  })), [r]);

  const exportFile = async (kind) => {
    setBusy(kind);
    try { await (kind === "pdf" ? api.reportPdf(type, applied) : api.reportCsv(type, applied)); }
    catch (e) { toast.error(getErrorMessage(e)); }
    finally { setBusy(""); }
  };

  const moneyChart = r && r.totals.some((x) => x.kind === "money") && ["premiums", "payments", "commissions", "revenue-monthly", "revenue-yearly", "agents"].includes(r.type);
  return (
    <div className="stack-lg">
      <Card>
        <div className="row" style={{ flexWrap: "wrap", alignItems: "flex-end", gap: 12 }}>
          <Select label={t("adm.reportType")} value={type} onChange={(e) => setType(e.target.value)} options={types.map((x) => ({ value: x.type, label: x.title }))} />
          <Input label={t("common.from")} type="date" value={range.from} onChange={(e) => setRange((x) => ({ ...x, from: e.target.value }))} />
          <Input label={t("common.to")} type="date" value={range.to} onChange={(e) => setRange((x) => ({ ...x, to: e.target.value }))} />
          <Button onClick={() => setApplied({ ...range })}>{t("common.apply")}</Button>
          <span className="grow" />
          <Button variant="outline" icon={FileDown} loading={busy === "pdf"} onClick={() => exportFile("pdf")}>{t("adm.exportPdf")}</Button>
          <Button variant="outline" icon={Download} loading={busy === "csv"} onClick={() => exportFile("csv")}>{t("adm.exportCsv")}</Button>
        </div>
      </Card>
      {report.error ? <Card><ErrorState error={report.error} onRetry={report.reload} /></Card> : !r ? <Card><SkeletonRows rows={6} /></Card> : (
        <>
          <div className="grid grid-4">
            {r.totals.map((x) => (
              <div key={x.label} className="card" style={{ padding: 16 }}>
                <div className="stat-card__label">{x.label}</div>
                <div className="stat-card__value">{x.kind === "money" ? formatMoney(x.value) : formatNumber(x.value)}</div>
              </div>
            ))}
          </div>
          {r.chart.length > 0 && (
            <Card title={r.title} subtitle={`${formatDate(r.from)} – ${formatDate(r.to)}`}>
              <GroupedBarChart data={r.chart.map((b) => ({ label: b.label, v1: b.value, v2: b.value2 }))}
                series={[{ key: "v1", label: r.chartLabel || "" }, ...(r.chartLabel2 ? [{ key: "v2", label: r.chartLabel2 }] : [])]}
                format={moneyChart ? undefined : (v) => formatNumber(v)} />
            </Card>
          )}
          <Card flush title={`${r.title} (${formatNumber(r.rows.length)})`}>
            {r.truncated && <div style={{ padding: "0 20px" }}><Alert tone="warning">{t("adm.truncated")}</Alert></div>}
            <DataTable columns={columns} rows={r.rows.map((row, i) => ({ ...row, __id: i }))} rowKey="__id" loading={report.loading} />
          </Card>
        </>
      )}
    </div>
  );
}

/** Empty state for a list page with an optional call to action. */
export function ListEmpty({ icon, title, message, action }) {
  return <EmptyState icon={icon} title={title} message={message} action={action} />;
}
