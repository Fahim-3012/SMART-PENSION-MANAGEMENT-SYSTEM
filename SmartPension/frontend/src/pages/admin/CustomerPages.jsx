import { useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { Ban, CheckCircle2, Eye, KeyRound, LockOpen, Pencil, PowerOff, ScanFace, UserCog, UserPlus, Users, XCircle } from "lucide-react";
import { adminApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import {
  Alert, Button, Card, ConfirmDialog, DataTable, ErrorState, Input, Modal, PageHeader, Pagination, ReasonDialog, Select, Skeleton, StatusBadge, Tabs, Textarea,
} from "../../components/ui";
import { Facts } from "../../components/insurance/Widgets";
import { LoginHistoryTable } from "../shared/ProfilePage";
import { CreateCustomerModal } from "../agent/AgentCustomerPages";
import { GENDERS, openBlob, toInputDate } from "../../lib/format";

export function CustomersPage() {
  const { t, formatDate, formatNumber } = useI18n();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const [status, setStatus] = useState("");
  const [kyc, setKyc] = useState("");
  const [search, setSearch] = useState(params.get("search") || "");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [agentId, setAgentId] = useState("");
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.customers({ status, kyc, search: q, page, pageSize }), [status, kyc, q, page]);
  const agents = useApi(() => adminApi.agents({ status: "Active" }), []);

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.customers")} actions={<Button icon={UserPlus} onClick={() => setCreating(true)}>{t("agt.addCustomer")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={["", "Active", "Suspended", "Deactivated"].map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
          <Select aria-label={t("dash.kycStatus")} value={kyc} onChange={(e) => { setKyc(e.target.value); setPage(1); }} placeholder={`${t("dash.kycStatus")}: ${t("common.all")}`}
            options={["NotSubmitted", "Pending", "Verified", "Rejected"].map((s) => ({ value: s, label: t(`status.${s}`) }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("adm.searchPh")} value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Users}
          onRowClick={(r) => navigate(`/admin/customers/${r.id}`)} columns={[
            { key: "fullName", header: t("common.name"), render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted mono">{r.customerCode}</div></> },
            { key: "contact", header: t("common.phone"), render: (r) => <><div>{r.phone}</div><div className="text-xs text-muted">{r.email}</div></> },
            { key: "nidMasked", header: t("auth.nid"), render: (r) => <span className="mono">{r.nidMasked}</span> },
            { key: "policies", header: t("nav.policies"), align: "right", render: (r) => `${formatNumber(r.activePolicyCount)} / ${formatNumber(r.policyCount)}` },
            { key: "agentName", header: t("common.agent"), render: (r) => r.agentName || "—" },
            { key: "kycStatus", header: t("dash.kycStatus"), render: (r) => <StatusBadge status={r.kycStatus} /> },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
            { key: "createdAt", header: t("common.created"), render: (r) => formatDate(r.createdAt) },
          ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>
      <CreateCustomerModal open={creating} onClose={() => setCreating(false)} create={(body) => adminApi.createCustomer(body, agentId || null)}
        onCreated={() => { setCreating(false); list.reload(); }}
        extra={<Select label={t("common.agent")} value={agentId} onChange={(e) => setAgentId(e.target.value)} placeholder={t("adm.noAgent")}
          options={(agents.data || []).map((a) => ({ value: String(a.id), label: `${a.fullName} (${a.agentCode})` }))} />} />
    </div>
  );
}

export function CustomerDetailPage() {
  const { id } = useParams();
  const { t, formatMoney, formatDate, formatDateTime } = useI18n();
  const toast = useToast();
  const detail = useApi(() => adminApi.customer(id), [id]);
  const agents = useApi(() => adminApi.agents({ status: "Active" }), []);
  const { busy, run } = useAction();
  const [dialog, setDialog] = useState(null);
  const [agentId, setAgentId] = useState("");
  const [edit, setEdit] = useState(null);
  const [editErrors, setEditErrors] = useState({});
  const [nid, setNid] = useState(null);

  if (detail.error) return <Card><ErrorState error={detail.error} onRetry={detail.reload} /></Card>;
  if (!detail.data) return <Skeleton height={480} radius={18} />;
  const d = detail.data;
  const p = d.profile;
  const userId = d.userId;
  const done = () => { setDialog(null); detail.reload(); };
  const view = (side) => openBlob(() => adminApi.customerNidUrl(id, side)).catch((e) => toast.error(getErrorMessage(e)));

  const saveEdit = async () => {
    try {
      await adminApi.updateCustomer(id, { ...edit, monthlyIncome: edit.monthlyIncome === "" ? null : Number(edit.monthlyIncome) });
      toast.success(t("prof.updated")); setEdit(null); detail.reload();
    } catch (e) { setEditErrors(getFieldErrors(e)); toast.error(getErrorMessage(e)); }
  };
  const setE = (k) => (e) => setEdit((f) => ({ ...f, [k]: e.target.value }));

  return (
    <div className="stack-lg">
      <PageHeader title={p.fullName} subtitle={`${p.customerCode} · ${p.email}`}
        actions={<>
          <StatusBadge status={p.status} />
          <Button variant="outline" icon={Pencil} onClick={() => { setEditErrors({}); setEdit({ fullName: p.fullName, fullNameBn: p.fullNameBn || "", phone: p.phone, address: p.address, occupation: p.occupation, monthlyIncome: p.monthlyIncome ?? "", dateOfBirth: toInputDate(p.dateOfBirth), gender: p.gender }); }}>{t("common.edit")}</Button>
          <Button variant="ghost" icon={UserCog} onClick={() => { setAgentId(p.agentId ? String(p.agentId) : ""); setDialog("agent"); }}>{t("adm.assignAgent")}</Button>
          {p.status === "Active"
            ? <><Button variant="ghost" icon={Ban} onClick={() => setDialog("suspend")}>{t("adm.suspend")}</Button><Button variant="ghost" icon={PowerOff} onClick={() => setDialog("deactivate")}>{t("adm.deactivateCustomer")}</Button></>
            : <Button variant="secondary" icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.activateCustomer(id), { onSuccess: done })}>{t("adm.reactivate")}</Button>}
        </>} />
      {p.statusReason && p.status !== "Active" && <Alert tone="danger">{p.statusReason}</Alert>}

      <div className="grid grid-3">
        <Card title={t("prof.personal")}>
          <Facts items={[
            [t("auth.nid"), <span key="n" className="mono">{nid || p.nidNumber} {!nid && <Button size="sm" variant="ghost" icon={Eye}
              onClick={() => adminApi.customerNidNumber(id).then((r) => setNid(r.nidNumber)).catch((e) => toast.error(getErrorMessage(e)))}>{t("common.reveal")}</Button>}</span>],
            [t("auth.dob"), `${formatDate(p.dateOfBirth)} (${p.age})`], [t("auth.gender"), t(`gender.${p.gender}`)],
            [t("auth.mobile"), p.phone], [t("auth.address"), p.address], [t("auth.occupation"), p.occupation],
            [t("auth.income"), p.monthlyIncome != null ? formatMoney(p.monthlyIncome) : "—"], [t("common.agent"), p.agentName ? `${p.agentName} (${p.agentCode})` : "—"],
            [t("prof.emailVerified"), p.emailConfirmed ? t("common.yes") : t("common.no")], [t("prof.lastLogin"), formatDateTime(d.lastLoginAt)],
          ]} />
        </Card>
        <Card title={t("nav.identityReview")} actions={<StatusBadge status={p.kycStatus} />}>
          <div className="stack">
            {p.kycNote && <Alert tone="danger">{p.kycNote}</Alert>}
            <div className="row" style={{ flexWrap: "wrap" }}>
              {p.hasNidFront && <Button size="sm" variant="outline" icon={Eye} onClick={() => view("front")}>{t("kyc.viewFront")}</Button>}
              {p.hasNidBack && <Button size="sm" variant="outline" icon={Eye} onClick={() => view("back")}>{t("kyc.viewBack")}</Button>}
              {p.faceEnrolled && <Button size="sm" variant="outline" icon={ScanFace} onClick={() => view("face")}>{t("adm.enrolledFace")}</Button>}
            </div>
            <p className="text-sm text-muted">{p.faceEnrolled ? t("face.enrolledOn", { date: formatDate(p.faceEnrolledAt) }) : t("face.notEnrolled")}</p>
            {p.kycStatus !== "Verified" && p.hasNidFront && (
              <div className="row">
                <Button size="sm" icon={CheckCircle2} loading={busy} onClick={() => run(() => adminApi.verifyKyc(id), { onSuccess: done })}>{t("adm.kycVerify")}</Button>
                <Button size="sm" variant="outline" icon={XCircle} onClick={() => setDialog("kycReject")}>{t("adm.kycReject")}</Button>
              </div>
            )}
            {p.faceEnrolled && <Button size="sm" variant="ghost" onClick={() => setDialog("resetFace")}>{t("adm.resetFace")}</Button>}
          </div>
        </Card>
        <Card title={t("dash.checklist")}>
          <Facts items={[[t("pol.paid"), formatMoney(d.premiumsPaid)], [t("dash.claimsPaid"), formatMoney(d.claimsPaid)], [t("nav.complaints"), d.complaints]]} />
          <div className="stack-sm mt-4">
            {userId && <Button size="sm" variant="outline" icon={KeyRound} loading={busy} onClick={() => run(() => adminApi.sendPasswordReset(userId))}>{t("adm.sendReset")}</Button>}
            {userId && <Button size="sm" variant="ghost" icon={LockOpen} loading={busy} onClick={() => run(() => adminApi.unlockAccount(userId))}>{t("adm.unlock")}</Button>}
          </div>
        </Card>
      </div>

      <Card flush title={t("nav.policies")}>
        <DataTable rows={d.policies} emptyTitle={t("pol.empty")} columns={[
          { key: "policyNumber", header: t("pol.number"), render: (r) => <Link to={`/admin/policies/${r.id}`} className="mono">{r.policyNumber}</Link> },
          { key: "planName", header: t("common.plan") },
          { key: "coverageAmount", header: t("plan.coverage"), align: "right", render: (r) => formatMoney(r.coverageAmount) },
          { key: "period", header: t("pol.period"), render: (r) => (r.startDate ? `${formatDate(r.startDate)} – ${formatDate(r.endDate)}` : "—") },
          { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
        ]} />
      </Card>
      <div className="grid grid-2">
        <Card flush title={t("nav.claims")}>
          <DataTable rows={d.claims} emptyTitle={t("clm.empty")} columns={[
            { key: "claimNumber", header: t("clm.number"), render: (r) => <Link to={`/admin/claims/${r.id}`} className="mono">{r.claimNumber}</Link> },
            { key: "claimAmount", header: t("clm.claimed"), align: "right", render: (r) => formatMoney(r.claimAmount) },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          ]} />
        </Card>
        <Card flush title={t("nav.bank")}>
          <DataTable rows={d.bankAccounts} emptyTitle={t("bank.empty")} columns={[
            { key: "bankName", header: t("bank.bankName"), render: (r) => <><div>{r.bankName}</div><div className="text-xs text-muted">{r.branchName}</div></> },
            { key: "accountNumber", header: t("bank.number"), render: (r) => <span className="mono">{r.accountNumber}</span> },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.status} /> },
          ]} />
        </Card>
      </div>
      <div className="grid grid-2">
        <Card flush title={t("nav.nominees")}>
          <DataTable rows={d.nominees} emptyTitle={t("nom.empty")} columns={[
            { key: "fullName", header: t("common.name") },
            { key: "relationship", header: t("nom.relationship") },
            { key: "sharePercentage", header: t("nom.share"), align: "right", render: (r) => `${r.sharePercentage}%` },
            { key: "status", header: t("common.status"), render: (r) => <StatusBadge status={r.isDeleted ? "Cancelled" : r.status} /> },
          ]} />
        </Card>
        <Card flush title={t("prof.loginHistory")}><LoginHistoryTable rows={d.loginHistory} /></Card>
      </div>

      <ReasonDialog open={dialog === "suspend"} title={t("adm.suspend")} confirmLabel={t("adm.suspend")} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={(reason) => run(() => adminApi.suspendCustomer(id, reason), { onSuccess: done })} />
      <ReasonDialog open={dialog === "deactivate"} title={t("adm.deactivateCustomer")} confirmLabel={t("common.deactivate")} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={(reason) => run(() => adminApi.deactivateCustomer(id, reason), { onSuccess: done })} />
      <ReasonDialog open={dialog === "kycReject"} title={t("adm.kycReject")} loading={busy}
        onCancel={() => setDialog(null)} onConfirm={(reason) => run(() => adminApi.rejectKyc(id, reason), { onSuccess: done })} />
      <ConfirmDialog open={dialog === "resetFace"} title={t("adm.resetFace")} message={t("adm.resetFaceMsg")} tone="danger" loading={busy}
        onCancel={() => setDialog(null)} onConfirm={() => run(() => adminApi.resetFace(id), { onSuccess: done })} />
      <Modal open={dialog === "agent"} onClose={() => setDialog(null)} title={t("adm.assignAgent")} closeDisabled={busy}
        footer={<><Button variant="outline" onClick={() => setDialog(null)}>{t("common.cancel")}</Button>
          <Button loading={busy} onClick={() => run(() => adminApi.assignCustomerAgent(id, agentId ? Number(agentId) : null), { onSuccess: done })}>{t("common.save")}</Button></>}>
        <Select label={t("common.agent")} value={agentId} onChange={(e) => setAgentId(e.target.value)} placeholder={t("adm.noAgent")}
          options={(agents.data || []).map((a) => ({ value: String(a.id), label: `${a.fullName} (${a.agentCode}) · ${a.region}` }))} />
      </Modal>
      <Modal open={!!edit} onClose={() => setEdit(null)} title={t("adm.editCustomer")} size="lg"
        footer={<><Button variant="outline" onClick={() => setEdit(null)}>{t("common.cancel")}</Button><Button onClick={saveEdit}>{t("common.save")}</Button></>}>
        {edit && (
          <div className="form-grid">
            <Input label={t("auth.fullName")} value={edit.fullName} onChange={setE("fullName")} error={editErrors.fullName} />
            <Input label={t("auth.fullNameBn")} value={edit.fullNameBn} onChange={setE("fullNameBn")} />
            <Input label={t("auth.mobile")} value={edit.phone} onChange={setE("phone")} error={editErrors.phone} />
            <Input label={t("auth.dob")} type="date" value={edit.dateOfBirth} onChange={setE("dateOfBirth")} />
            <Select label={t("auth.gender")} value={edit.gender} onChange={setE("gender")} options={GENDERS.map((g) => ({ value: g, label: t(`gender.${g}`) }))} />
            <Input label={t("auth.occupation")} value={edit.occupation} onChange={setE("occupation")} error={editErrors.occupation} />
            <Input label={t("auth.income")} type="number" value={edit.monthlyIncome} onChange={setE("monthlyIncome")} />
            <Textarea label={t("auth.address")} rows={2} value={edit.address} onChange={setE("address")} error={editErrors.address} />
          </div>
        )}
      </Modal>
    </div>
  );
}
