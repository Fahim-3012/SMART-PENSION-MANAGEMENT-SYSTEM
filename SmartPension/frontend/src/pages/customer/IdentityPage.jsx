import { useRef, useState } from "react";
import { BrainCircuit, Eye, FileUp, FileText, Paperclip } from "lucide-react";
import { identityApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Alert, Button, Card, DataTable, ErrorState, PageHeader, Skeleton, StatusBadge } from "../../components/ui";
import FaceAiVerify from "../../components/insurance/FaceAiVerify";
import { openBlob } from "../../lib/format";

function FilePick({ label, file, onPick }) {
  const { t } = useI18n();
  const ref = useRef(null);
  return (
    <div className="field">
      <span className="field__label">{label}</span>
      <div className="row">
        <Button variant="outline" icon={Paperclip} onClick={() => ref.current?.click()}>{t("common.chooseFiles")}</Button>
        <span className="text-sm text-muted">{file ? file.name : t("common.noFile")}</span>
      </div>
      <input ref={ref} type="file" hidden accept="application/pdf,image/jpeg,image/png,image/webp" onChange={(e) => onPick(e.target.files?.[0] || null)} />
      <span className="field__hint">{t("common.fileHint")}</span>
    </div>
  );
}

export default function IdentityPage() {
  const { t, formatDateTime, formatDate } = useI18n();
  const toast = useToast();
  const status = useApi(() => identityApi.status(), []);
  const [front, setFront] = useState(null);
  const [back, setBack] = useState(null);
  const [busy, setBusy] = useState(false);

  if (status.error) return <Card><ErrorState error={status.error} onRetry={status.reload} /></Card>;
  if (!status.data) return <Skeleton height={420} radius={18} />;
  const s = status.data;

  const submit = async () => {
    if (!front && !s.hasNidFront) { toast.error(t("kyc.notSubmittedMsg")); return; }
    setBusy(true);
    try { await identityApi.uploadDocuments(front, back); toast.success(t("kyc.submitted")); setFront(null); setBack(null); status.reload(); }
    catch (e) { toast.error(getErrorMessage(e)); }
    finally { setBusy(false); }
  };
  const view = (side) => openBlob(() => identityApi.nidUrl(side)).catch((e) => toast.error(getErrorMessage(e)));
  const message = { Verified: ["success", t("kyc.verifiedMsg")], Pending: ["warning", t("kyc.pendingMsg")],
    Rejected: ["danger", t("kyc.rejectedMsg", { note: s.kycNote || "" })], NotSubmitted: ["info", t("kyc.notSubmittedMsg")] }[s.kycStatus];

  return (
    <div className="stack-lg">
      <PageHeader title={t("kyc.title")} subtitle={t("kyc.sub")} actions={<StatusBadge status={s.kycStatus} />} />
      <Alert tone={message[0]} title={t("kyc.status")}>{message[1]}</Alert>

      <div className="grid grid-2">
        <Card title={t("kyc.docs")} actions={<FileText size={20} aria-hidden />}>
          <div className="stack">
            {s.kycStatus !== "Verified" && (
              <>
                <FilePick label={t("kyc.front")} file={front} onPick={setFront} />
                <FilePick label={t("kyc.back")} file={back} onPick={setBack} />
                <Button icon={FileUp} loading={busy} onClick={submit} disabled={!front && !back && s.kycStatus === "Pending"} style={{ alignSelf: "flex-start" }}>{t("kyc.submit")}</Button>
              </>
            )}
            <div className="row">
              {s.hasNidFront && <Button size="sm" variant="ghost" icon={Eye} onClick={() => view("front")}>{t("kyc.viewFront")}</Button>}
              {s.hasNidBack && <Button size="sm" variant="ghost" icon={Eye} onClick={() => view("back")}>{t("kyc.viewBack")}</Button>}
            </div>
            {s.kycSubmittedAt && <p className="text-xs text-muted">{t("status.Submitted")}: {formatDateTime(s.kycSubmittedAt)}</p>}
            <Alert tone="info">{t("auth.nidNotice")}</Alert>
          </div>
        </Card>
        <Card title={t("kyc.faceSection")} actions={<BrainCircuit size={20} aria-hidden />}>
          <div className="stack">
            <p className="text-sm">{s.faceEnrolled ? t("face.enrolledOn", { date: formatDate(s.faceEnrolledAt) }) : t("face.notEnrolled")}</p>
            <Alert tone="demo" title={t("face.demoTitle")}>{t("face.demoNote")}</Alert>
            <FaceAiVerify enrolled={s.faceEnrolled} threshold={s.threshold} onDone={() => status.reload()} />
          </div>
        </Card>
      </div>

      <Card flush title={t("kyc.history")}>
        <DataTable rows={s.history} emptyTitle={t("common.noData")} columns={[
          { key: "submittedAt", header: t("common.date"), render: (r) => formatDateTime(r.submittedAt) },
          { key: "purpose", header: t("common.type"), render: (r) => <StatusBadge status={r.purpose} /> },
          { key: "method", header: t("face.methodCol"), render: (r) => t(`face.method.${r.method}`) },
          { key: "matchDistance", header: t("face.distanceCol"), align: "right", render: (r) => (r.matchDistance != null ? r.matchDistance.toFixed(3) : "—") },
          { key: "status", header: t("common.status"), render: (r) => <>{<StatusBadge status={r.status} />}{r.rejectionReason && <div className="text-xs text-muted">{r.rejectionReason}</div>}</> },
        ]} />
      </Card>
    </div>
  );
}
