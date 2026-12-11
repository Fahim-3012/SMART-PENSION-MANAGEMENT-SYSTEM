import { useMemo, useState } from "react";
import { Link } from "react-router-dom";
import { ArrowDownToLine, Banknote, CalendarClock, CheckCircle2, Circle, HandCoins, History, Landmark, PiggyBank, Undo2, Wallet } from "lucide-react";
import { bankApi, pensionApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import {
  Alert, Button, Card, ConfirmDialog, DataTable, EmptyState, ErrorState, Input, Modal, PageHeader, Pagination,
  Select, SkeletonCards, StatCard, StatusBadge, Tabs, Textarea,
} from "../../components/ui";

const WITHDRAWAL_TABS = ["", "Pending", "Approved", "Paid", "Rejected", "Cancelled"];
const LEDGER_TABS = ["", "Credit", "Debit"];
const PAGE_SIZE = 10;

/** Pensioner: pension balance, withdrawal requests and the full history of credits and withdrawals. */
export default function PensionPage() {
  const { t, formatMoney, formatDate, formatDateTime } = useI18n();
  const toast = useToast();
  const account = useApi(() => pensionApi.account(), []);

  const [wStatus, setWStatus] = useState("");
  const [wPage, setWPage] = useState(1);
  const withdrawals = useApi(() => pensionApi.withdrawals({ status: wStatus, page: wPage, pageSize: PAGE_SIZE }), [wStatus, wPage]);

  const [lType, setLType] = useState("");
  const [lPage, setLPage] = useState(1);
  // Loads after the account: opening the page can add this month's pension, which must show in the history.
  const ledger = useApi(() => (account.data ? pensionApi.transactions({ status: lType, page: lPage, pageSize: PAGE_SIZE }) : Promise.resolve(null)),
    [lType, lPage, account.data?.balance, account.data?.lastCreditAt]);

  const banks = useApi(() => bankApi.list(), []);
  const verifiedBanks = useMemo(() => (banks.data || []).filter((b) => b.status === "Verified"), [banks.data]);

  const [open, setOpen] = useState(false);
  const [form, setForm] = useState({ amount: "", bankAccountId: "", note: "" });
  const [errors, setErrors] = useState({});
  const [saving, setSaving] = useState(false);
  const [cancelling, setCancelling] = useState(null);
  const { busy, run } = useAction();

  const reloadAll = () => { account.reload(); withdrawals.reload(); ledger.reload(); };

  const a = account.data;
  const canWithdraw = !!a && a.linked && a.accountActive && a.kycVerified && a.hasVerifiedBank && a.available >= a.minWithdrawal && a.available > 0;

  const startRequest = () => {
    const primary = verifiedBanks.find((b) => b.isPrimary) || verifiedBanks[0];
    setForm({ amount: "", bankAccountId: primary ? String(primary.id) : "", note: "" });
    setErrors({});
    setOpen(true);
  };
  const set = (k) => (e) => { setForm((f) => ({ ...f, [k]: e.target.value })); setErrors((x) => ({ ...x, [k]: undefined })); };

  const submit = async (e) => {
    e.preventDefault();
    const amount = Number(form.amount);
    const v = {};
    if (!form.amount || Number.isNaN(amount) || amount <= 0) v.amount = t("pen.amountRequired");
    else if (amount < a.minWithdrawal) v.amount = t("pen.minIs", { amount: formatMoney(a.minWithdrawal) });
    else if (amount > a.maxWithdrawal) v.amount = t("pen.maxIs", { amount: formatMoney(a.maxWithdrawal) });
    else if (amount > a.available) v.amount = t("pen.upTo", { amount: formatMoney(a.available) });
    if (!form.bankAccountId) v.bankAccountId = t("pen.chooseBank");
    setErrors(v);
    if (Object.keys(v).length) return;
    setSaving(true);
    try {
      const res = await pensionApi.requestWithdrawal({ amount, bankAccountId: Number(form.bankAccountId), note: form.note.trim() || null });
      toast.success(t("pen.requested", { number: res.withdrawalNumber }));
      setOpen(false);
      setWStatus("");
      setWPage(1);
      reloadAll();
    } catch (err) {
      setErrors(getFieldErrors(err));
      toast.error(getErrorMessage(err));
    } finally {
      setSaving(false);
    }
  };

  if (account.error) return <Card><ErrorState error={account.error} onRetry={account.reload} /></Card>;

  return (
    <div className="stack-lg">
      <PageHeader title={t("pen.title")} subtitle={t("pen.sub")}
        actions={<Button icon={ArrowDownToLine} onClick={startRequest} disabled={!canWithdraw}>{t("pen.withdraw")}</Button>} />

      {!a ? <SkeletonCards count={4} /> : !a.linked ? (
        <Card><EmptyState icon={PiggyBank} title={t("pen.notLinked")} message={t("pen.notLinkedMsg")} /></Card>
      ) : (
        <>
          {!a.accountActive && <Alert tone="danger">{t("pen.inactive")}</Alert>}
          {a.accountActive && !canWithdraw && (
            <Card title={t("pen.stepsTitle")} subtitle={t("pen.stepsSub")}>
              <ul className="stack-sm" style={{ listStyle: "none", margin: 0, padding: 0 }}>
                {[
                  { ok: a.kycVerified, label: t("pen.stepKyc"), to: "/app/identity", action: t("nav.identity") },
                  { ok: a.hasVerifiedBank, label: (banks.data || []).some((b) => b.status === "Pending") ? t("pen.stepBankWaiting") : t("pen.stepBank"),
                    to: "/app/bank-accounts", action: t("nav.bank") },
                  { ok: a.available >= a.minWithdrawal && a.available > 0, label: t("pen.stepBalance", { min: formatMoney(a.minWithdrawal), amount: formatMoney(a.available) }) },
                ].map((step, i) => (
                  <li key={i} className="row" style={{ gap: 10, alignItems: "center" }}>
                    {step.ok
                      ? <CheckCircle2 size={20} aria-hidden style={{ color: "var(--c-success)", flexShrink: 0 }} />
                      : <Circle size={20} aria-hidden style={{ color: "var(--c-warning)", flexShrink: 0 }} />}
                    <span className="grow">{step.label}</span>
                    <span className="sr-only">{step.ok ? t("pen.done") : t("pen.todo")}</span>
                    {!step.ok && step.to && <Link to={step.to} className="btn btn--sm btn--outline">{step.action}</Link>}
                  </li>
                ))}
              </ul>
            </Card>
          )}
          {a.pendingAmount > 0 && <Alert tone="info">{t("pen.pendingHold", { amount: formatMoney(a.pendingAmount) })}</Alert>}

          <div className="grid grid-4">
            <StatCard index={0} label={t("pen.balance")} value={formatMoney(a.balance)} icon={Wallet} tone="primary"
              hint={a.lastCreditAt ? t("pen.lastCredit", { date: formatDate(a.lastCreditAt) }) : t("pen.noCreditYet")} />
            <StatCard index={1} label={t("pen.available")} value={formatMoney(a.available)} icon={HandCoins} tone="secondary"
              hint={t("pen.limits", { min: formatMoney(a.minWithdrawal), max: formatMoney(a.maxWithdrawal) })} />
            <StatCard index={2} label={t("pen.monthly")} value={formatMoney(a.monthlyPension)} icon={CalendarClock} tone="accent"
              hint={a.pensionId ? `${t("plog.pensionId")}: ${a.pensionId}` : undefined} />
            <StatCard index={3} label={t("pen.totalWithdrawn")} value={formatMoney(a.totalWithdrawn)} icon={Banknote} tone="info"
              hint={t("pen.totalCredited", { amount: formatMoney(a.totalCredited) })} />
          </div>
        </>
      )}

      <Card flush title={t("pen.withdrawalHistory")} subtitle={t("pen.withdrawalHistorySub")}>
        <div className="toolbar">
          <Tabs value={wStatus} onChange={(v) => { setWStatus(v); setWPage(1); }}
            tabs={WITHDRAWAL_TABS.map((s) => ({ value: s, label: s ? t(`status.${s}`) : t("common.all") }))} />
        </div>
        <DataTable rows={withdrawals.data?.items} loading={withdrawals.loading} error={withdrawals.error} onRetry={withdrawals.reload}
          emptyIcon={History} emptyTitle={t("pen.noWithdrawals")} columns={[
            { key: "withdrawalNumber", header: t("pen.number"), render: (r) => <span className="mono">{r.withdrawalNumber}</span> },
            { key: "requestedAt", header: t("pen.requestedOn"), render: (r) => formatDateTime(r.requestedAt) },
            { key: "amount", header: t("common.amount"), align: "right", render: (r) => <strong>{formatMoney(r.amount)}</strong> },
            { key: "bank", header: t("pen.toAccount"), render: (r) => <><div>{r.bankName}</div><div className="text-xs mono">{r.accountNumber}</div></> },
            { key: "status", header: t("common.status"), render: (r) => <>
              <StatusBadge status={r.status} />
              {r.rejectionReason && <div className="text-xs text-muted">{r.rejectionReason}</div>}
            </> },
            { key: "paid", header: t("pen.paidOn"), render: (r) => r.paidAt
              ? <><div>{formatDate(r.paidAt)}</div><div className="text-xs mono">{r.reference}</div></>
              : r.status === "Approved" ? <span className="text-xs text-muted">{t("pen.sendingSoon")}</span> : "—" },
            { key: "actions", header: t("common.actions"), render: (r) => r.status === "Pending"
              ? <Button size="sm" variant="ghost" icon={Undo2} onClick={() => setCancelling(r)}>{t("pen.cancelRequest")}</Button> : null },
          ]} />
        <Pagination page={wPage} pageSize={PAGE_SIZE} total={withdrawals.data?.total} onChange={setWPage} />
      </Card>

      <Card flush title={t("pen.ledger")} subtitle={t("pen.ledgerSub")}>
        <div className="toolbar">
          <Tabs value={lType} onChange={(v) => { setLType(v); setLPage(1); }}
            tabs={LEDGER_TABS.map((s) => ({ value: s, label: s ? t(`pen.type.${s}`) : t("common.all") }))} />
        </div>
        <DataTable rows={ledger.data?.items} loading={ledger.loading} error={ledger.error} onRetry={ledger.reload}
          emptyIcon={Landmark} emptyTitle={t("pen.noLedger")} columns={[
            { key: "createdAt", header: t("common.date"), render: (r) => formatDate(r.createdAt) },
            { key: "description", header: t("pen.details"), render: (r) => <>
              <div>{r.description}</div>
              {r.withdrawalNumber && <div className="text-xs mono text-muted">{r.withdrawalNumber}</div>}
            </> },
            { key: "type", header: t("pen.typeCol"), render: (r) => <StatusBadge status={r.type} /> },
            { key: "amount", header: t("common.amount"), align: "right", render: (r) => (
              <strong style={{ color: r.type === "Credit" ? "var(--c-success)" : "var(--c-danger)" }}>
                {r.type === "Credit" ? "+" : "−"}{formatMoney(r.amount)}
              </strong>
            ) },
            { key: "balanceAfter", header: t("pen.balanceAfter"), align: "right", render: (r) => formatMoney(r.balanceAfter) },
          ]} />
        <Pagination page={lPage} pageSize={PAGE_SIZE} total={ledger.data?.total} onChange={setLPage} />
      </Card>

      <Modal open={open} onClose={() => setOpen(false)} title={t("pen.withdraw")} closeDisabled={saving}
        footer={<>
          <Button variant="outline" onClick={() => setOpen(false)} disabled={saving}>{t("common.cancel")}</Button>
          <Button type="submit" form="withdraw-form" loading={saving}>{t("pen.sendRequest")}</Button>
        </>}>
        {a && (
          <form id="withdraw-form" className="stack" onSubmit={submit} noValidate>
            <Alert tone="info">{t("pen.available")}: <strong>{formatMoney(a.available)}</strong> · {t("pen.limits", { min: formatMoney(a.minWithdrawal), max: formatMoney(a.maxWithdrawal) })}</Alert>
            <Input label={t("pen.amountLabel")} required type="number" inputMode="decimal" min={a.minWithdrawal} max={Math.min(a.available, a.maxWithdrawal)} step="1"
              value={form.amount} onChange={set("amount")} error={errors.amount} autoFocus />
            {verifiedBanks.length === 0 && <Alert tone="warning">{t("pen.needBank")}</Alert>}
            <Select label={t("pen.toAccount")} required value={form.bankAccountId} onChange={set("bankAccountId")} error={errors.bankAccountId}
              placeholder={t("pen.chooseBank")}
              options={verifiedBanks.map((b) => ({ value: String(b.id), label: `${b.bankName} · ${b.accountNumber}${b.isPrimary ? ` (${t("bank.primary")})` : ""}` }))} />
            <Textarea label={`${t("common.note")} (${t("common.optional")})`} rows={2} maxLength={300} value={form.note} onChange={set("note")} />
            <p className="text-sm text-muted">{t("pen.howItWorks")}</p>
          </form>
        )}
      </Modal>

      <ConfirmDialog open={!!cancelling} title={t("pen.cancelRequest")} message={t("pen.cancelConfirm", { number: cancelling?.withdrawalNumber || "" })}
        tone="danger" loading={busy} onCancel={() => setCancelling(null)}
        onConfirm={() => run(() => pensionApi.cancelWithdrawal(cancelling.id), { success: t("pen.cancelled"), onSuccess: () => { setCancelling(null); reloadAll(); } })} />
    </div>
  );
}
