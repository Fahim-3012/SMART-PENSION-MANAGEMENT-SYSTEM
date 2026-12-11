import { useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { CheckCircle2, ClipboardCheck, Hand, Save, Send, UserCog, XCircle } from "lucide-react";
import { adminApi, officerApi } from "../../api/services";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import {
  Alert, Badge, Button, Card, Checkbox, ErrorState, Input, PageHeader, ReasonDialog, Segmented, Select, Skeleton, StatusBadge, Textarea,
} from "../../components/ui";
import { ClaimCalculation, ClaimTimeline, DocumentList, Facts } from "../../components/insurance/Widgets";

/** Claim review for claim officers (verify, recommend, decide within limit) and admins (assign, decide). */
export default function ClaimReviewPage({ mode = "officer" }) {
  const { id } = useParams();
  const { t, formatMoney, formatDate, formatDateTime } = useI18n();
  const { user } = useAuth();
  const isAdmin = mode === "admin";
  const claim = useApi(() => (isAdmin ? adminApi.claim(id) : officerApi.claim(id)), [id, mode]);
  const officers = useApi(() => (isAdmin ? adminApi.officers() : Promise.resolve([])), [isAdmin]);
  const { busy, run } = useAction();
  const [review, setReview] = useState({ customerVerified: false, policyVerified: false, documentsVerified: false, notes: "" });
  const [rec, setRec] = useState({ recommendation: "Approve", amount: "", notes: "" });
  const [amount, setAmount] = useState("");
  const [officerId, setOfficerId] = useState("");
  const [rejecting, setRejecting] = useState(false);

  const d = claim.data;
  useEffect(() => {
    if (!d) return;
    setReview({ customerVerified: d.customerVerified, policyVerified: d.policyVerified, documentsVerified: d.documentsVerified, notes: d.officerNotes || "" });
    const suggested = d.claim.recommendedAmount ?? d.calculation?.payable ?? "";
    setAmount(suggested === "" ? "" : String(suggested));
    setRec((r) => ({ ...r, amount: d.calculation ? String(d.calculation.payable) : "" }));
    setOfficerId(d.claim.assignedOfficerId ? String(d.claim.assignedOfficerId) : "");
  }, [d]);

  if (claim.error) return <Card><ErrorState error={claim.error} onRetry={claim.reload} /></Card>;
  if (!d) return <Skeleton height={480} radius={18} />;
  const c = d.claim;
  const done = () => { setRejecting(false); claim.reload(); };
  const open = ["Submitted", "UnderReview", "Recommended"].includes(c.status);
  const mine = !isAdmin && c.assignedOfficerId === user?.officerId;
  const allChecked = review.customerVerified && review.policyVerified && review.documentsVerified;
  const docUrl = (docId) => (isAdmin ? adminApi.claimDocumentUrl(id, docId) : officerApi.documentUrl(id, docId));
  const decide = (approve, reason) => run(() => (isAdmin ? adminApi.decideClaim : officerApi.decide)(id, {
    approve, amount: approve && amount !== "" ? Number(amount) : null, reason: reason || null,
  }), { onSuccess: done });

  return (
    <div className="stack-lg">
      <PageHeader title={c.claimNumber} subtitle={`${c.customerName} · ${c.policyNumber} · ${c.planName}`} actions={<StatusBadge status={c.status} />} />

      <div className="grid grid-main">
        <div className="stack-lg">
          <Card title={t("common.details")}>
            <Facts items={[
              [t("clm.category"), c.category],
              [t("clm.incident"), formatDate(c.incidentDate)],
              [t("clm.claimed"), <strong key="a">{formatMoney(c.claimAmount)}</strong>],
              c.recommendedAmount != null && [t("off.recAmount"), formatMoney(c.recommendedAmount)],
              c.approvedAmount != null && [t("clm.approved"), <strong key="ap">{formatMoney(c.approvedAmount)}</strong>],
              [t("status.Submitted"), formatDateTime(c.submittedAt)],
              [t("common.officer"), c.assignedOfficerName || "—"],
              [t("clm.payoutAccount"), d.bankAccount ? <span key="b">{d.bankAccount.bankName} · <span className="mono">{d.bankAccount.accountNumber}</span> <StatusBadge status={d.bankAccount.status} /></span> : "—"],
            ]} />
            <h3 className="card__title mt-4">{t("clm.description")}</h3>
            <p style={{ whiteSpace: "pre-wrap" }}>{d.description}</p>
          </Card>
          <div className="grid grid-2">
            <Card title={t("common.customer")}>
              <Facts items={[
                [t("common.name"), isAdmin ? <Link key="n" to={`/admin/customers/${d.customer.id}`}>{d.customer.fullName}</Link> : d.customer.fullName],
                [t("common.code"), d.customer.customerCode],
                [t("auth.nid"), <span key="nid" className="mono">{d.customer.nidMasked}</span>],
                [t("auth.dob"), formatDate(d.customer.dateOfBirth)],
                [t("common.phone"), d.customer.phone],
                [t("dash.kycStatus"), <StatusBadge key="k" status={d.customer.kycStatus} />],
              ]} />
            </Card>
            <Card title={t("common.policy")}>
              <Facts items={[
                [t("pol.number"), <Link key="p" to={`/${isAdmin ? "admin" : "officer"}/policies/${d.policy.id}`}>{d.policy.policyNumber}</Link>],
                [t("common.status"), <StatusBadge key="s" status={d.policy.status} />],
                [t("plan.coverage"), formatMoney(d.policy.coverageAmount)],
                [t("pol.period"), `${formatDate(d.policy.startDate)} – ${formatDate(d.policy.endDate)}`],
                [t("common.agent"), d.policy.agentName || "—"],
              ]} />
            </Card>
          </div>
          <Card title={t("common.documents")}><DocumentList docs={d.documents} getUrl={docUrl} /></Card>
        </div>

        <div className="stack-lg">
          <Card title={t("clm.progress")}><ClaimTimeline claim={c} detail={d} /></Card>
          {d.calculation && <Card title={t("clm.calc")}><ClaimCalculation calc={d.calculation} /></Card>}

          {d.recommendation && (
            <Card title={t("off.recommend")}>
              <Badge tone={d.recommendation === "Approve" ? "success" : "danger"}>{t(`status.${d.recommendation}`)}</Badge>
              {d.officerNotes && <p className="text-sm mt-2" style={{ whiteSpace: "pre-wrap" }}>{d.officerNotes}</p>}
            </Card>
          )}
          {d.decisionReason && <Alert tone={c.status === "Rejected" ? "danger" : "info"} title={t("clm.decision")}>{d.decisionReason}</Alert>}
          {d.payment && (
            <Card title={t("clm.payout")}>
              <Facts items={[[t("common.amount"), formatMoney(d.payment.amount)], [t("common.status"), <StatusBadge key="s" status={d.payment.status} />],
                [t("common.reference"), d.payment.reference || "—"], [t("prem.paidOn"), d.payment.paidAt ? formatDateTime(d.payment.paidAt) : "—"]]} />
            </Card>
          )}

          {/* ----- Officer actions ----- */}
          {!isAdmin && c.status === "Submitted" && (!c.assignedOfficerId || mine) && (
            <Card><Button block icon={Hand} loading={busy} onClick={() => run(() => officerApi.take(id), { success: t("off.taken"), onSuccess: done })}>{t("off.take")}</Button></Card>
          )}
          {!isAdmin && mine && c.status === "UnderReview" && (
            <>
              <Card title={t("off.verify")} subtitle={d.officerApprovalLimit != null ? t("off.limit", { amount: formatMoney(d.officerApprovalLimit) }) : undefined}>
                <div className="stack">
                  <Checkbox label={t("off.customerOk")} checked={review.customerVerified} onChange={(v) => setReview((r) => ({ ...r, customerVerified: v }))} />
                  <Checkbox label={t("off.policyOk")} checked={review.policyVerified} onChange={(v) => setReview((r) => ({ ...r, policyVerified: v }))} />
                  <Checkbox label={t("off.docsOk")} checked={review.documentsVerified} onChange={(v) => setReview((r) => ({ ...r, documentsVerified: v }))} />
                  <Textarea label={t("off.notes")} rows={3} value={review.notes} onChange={(e) => setReview((r) => ({ ...r, notes: e.target.value }))} />
                  <Button variant="outline" icon={Save} loading={busy} onClick={() => run(() => officerApi.review(id, review), { success: t("off.reviewSaved"), onSuccess: done })}>{t("off.saveReview")}</Button>
                </div>
              </Card>
              {d.canDecide ? (
                <Card title={t("off.decide")}>
                  <div className="stack">
                    {!allChecked && <Alert tone="warning">{t("off.checklistFirst")}</Alert>}
                    <Input label={t("off.approveAmount")} type="number" min="1" value={amount} onChange={(e) => setAmount(e.target.value)}
                      hint={d.calculation ? `${t("clm.calcPayable")}: ${formatMoney(d.calculation.payable)}` : undefined} />
                    <div className="row">
                      <Button icon={CheckCircle2} loading={busy} disabled={!allChecked} onClick={() => decide(true)}>{t("off.approve")}</Button>
                      <Button variant="outline" icon={XCircle} onClick={() => setRejecting(true)}>{t("off.reject")}</Button>
                    </div>
                  </div>
                </Card>
              ) : (
                <Card title={t("off.recommend")}>
                  <div className="stack">
                    <Alert tone="info">{t("off.aboveLimit")}</Alert>
                    <Segmented label={t("off.recommend")} value={rec.recommendation} onChange={(v) => setRec((r) => ({ ...r, recommendation: v }))}
                      options={[{ value: "Approve", label: t("off.recommendApprove") }, { value: "Reject", label: t("off.recommendReject") }]} />
                    {rec.recommendation === "Approve" && (
                      <Input label={t("off.recAmount")} type="number" min="1" value={rec.amount} onChange={(e) => setRec((r) => ({ ...r, amount: e.target.value }))} />
                    )}
                    <Textarea label={t("off.notes")} required rows={3} value={rec.notes} onChange={(e) => setRec((r) => ({ ...r, notes: e.target.value }))} />
                    <Button icon={Send} loading={busy} disabled={rec.notes.trim().length < 5 || (rec.recommendation === "Approve" && !allChecked)}
                      onClick={() => run(() => officerApi.recommend(id, { recommendation: rec.recommendation, amount: rec.recommendation === "Approve" && rec.amount ? Number(rec.amount) : null, notes: rec.notes }), { onSuccess: done })}>
                      {t("off.recommend")}
                    </Button>
                  </div>
                </Card>
              )}
            </>
          )}

          {/* ----- Admin actions ----- */}
          {isAdmin && ["Submitted", "UnderReview"].includes(c.status) && (
            <Card title={t("adm.assignOfficer")}>
              <div className="row" style={{ alignItems: "flex-end" }}>
                <Select className="grow" label={t("common.officer")} value={officerId} onChange={(e) => setOfficerId(e.target.value)} placeholder={t("auth.select")}
                  options={(officers.data || []).filter((o) => o.status === "Active").map((o) => ({ value: String(o.id), label: `${o.fullName} · ${formatMoney(o.approvalLimit)}` }))} />
                <Button icon={UserCog} loading={busy} disabled={!officerId} onClick={() => run(() => adminApi.assignClaim(id, Number(officerId)), { onSuccess: done })}>{t("common.save")}</Button>
              </div>
            </Card>
          )}
          {isAdmin && open && (
            <Card title={t("off.decide")}>
              <div className="stack">
                <Input label={t("off.approveAmount")} type="number" min="1" value={amount} onChange={(e) => setAmount(e.target.value)}
                  hint={d.calculation ? `${t("clm.calcPayable")}: ${formatMoney(d.calculation.payable)}` : undefined} />
                <div className="row">
                  <Button icon={CheckCircle2} loading={busy} onClick={() => decide(true)}>{t("off.approve")}</Button>
                  <Button variant="outline" icon={XCircle} onClick={() => setRejecting(true)}>{t("off.reject")}</Button>
                </div>
              </div>
            </Card>
          )}
          {isAdmin && c.status === "Approved" && <Button variant="secondary" icon={ClipboardCheck} to="/admin/claim-payments">{t("nav.claimPayments")}</Button>}
        </div>
      </div>

      <ReasonDialog open={rejecting} title={t("off.reject")} message={`${c.claimNumber} — ${formatMoney(c.claimAmount)}`} loading={busy}
        onCancel={() => setRejecting(false)} onConfirm={(reason) => decide(false, reason)} />
    </div>
  );
}
