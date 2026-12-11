import { useState } from "react";
import { Banknote, CalendarPlus, CheckCircle2, Clock3, History, Send, Wallet, XCircle } from "lucide-react";
import { adminApi } from "../../api/services";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import {
  Button, Card, ConfirmDialog, DataTable, Input, Modal, PageHeader, Pagination, ReasonDialog, Select, StatCard, StatusBadge, Tabs,
} from "../../components/ui";

const TABS = ["Pending", "Approved", "Paid", "Rejected", "Cancelled", ""];

/** One customer's pension ledger (credits and withdrawals), opened from a withdrawal row. */
function LedgerModal({ customer, onClose }) {
  const { t, formatMoney, formatDate } = useI18n();
  const [page, setPage] = useState(1);
  const pageSize = 10;
  const ledger = useApi(() => (customer ? adminApi.customerPensionLedger(customer.id, { page, pageSize }) : Promise.resolve(null)), [customer?.id, page]);
  return (
    <Modal open={!!customer} onClose={onClose} title={`${t("pen.ledger")} · ${customer?.name || ""}`} size="lg">
      <DataTable rows={ledger.data?.items} loading={ledger.loading} error={ledger.error} onRetry={ledger.reload} emptyTitle={t("pen.noLedger")} columns={[
        { key: "createdAt", header: t("common.date"), render: (r) => formatDate(r.createdAt) },
        { key: "description", header: t("pen.details") },
        { key: "amount", header: t("common.amount"), align: "right", render: (r) => (
          <strong style={{ color: r.type === "Credit" ? "var(--c-success)" : "var(--c-danger)" }}>{r.type === "Credit" ? "+" : "−"}{formatMoney(r.amount)}</strong>
        ) },
        { key: "balanceAfter", header: t("pen.balanceAfter"), align: "right", render: (r) => formatMoney(r.balanceAfter) },
      ]} />
      <Pagination page={page} pageSize={pageSize} total={ledger.data?.total} onChange={setPage} />
    </Modal>
  );
}

/** Admin: pensioners' withdrawal requests (approve → mark paid, or reject) and the monthly pension credit. */
export default function WithdrawalsPage() {
  const { t, formatMoney, formatDate, formatDateTime, locale } = useI18n();
  const [status, setStatus] = useState("Pending");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const q = useDebounced(search);
  const pageSize = 20;
  const list = useApi(() => adminApi.withdrawals({ status, search: q, page, pageSize }), [status, q, page]);
  const stats = useApi(() => adminApi.pensionStats(), []);
  const { busy, run } = useAction();

  const [approving, setApproving] = useState(null);
  const [rejecting, setRejecting] = useState(null);
  const [paying, setPaying] = useState(null);
  const [reference, setReference] = useState("");
  const [ledgerOf, setLedgerOf] = useState(null);

  const now = new Date();
  const [crediting, setCrediting] = useState(false);
  const [period, setPeriod] = useState({ year: String(now.getFullYear()), month: String(now.getMonth() + 1) });

  const done = () => { setApproving(null); setRejecting(null); setPaying(null); list.reload(); stats.reload(); };
  const s = stats.data;
  const months = Array.from({ length: 12 }, (_, i) => ({
    value: String(i + 1), label: new Date(2026, i, 1).toLocaleString(locale, { month: "long" }),
  }));
  const years = [now.getFullYear() - 1, now.getFullYear(), now.getFullYear() + 1].map((y) => ({ value: String(y), label: String(y) }));

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.withdrawals")} subtitle={t("wd.sub")}
        actions={<Button icon={CalendarPlus} onClick={() => setCrediting(true)}>{t("wd.creditMonth")}</Button>} />

      <div className="grid grid-4">
        <StatCard index={0} loading={!s} label={t("wd.pending")} value={s ? `${s.pendingCount} · ${formatMoney(s.pendingAmount)}` : ""} icon={Clock3} tone="warning" />
        <StatCard index={1} loading={!s} label={t("wd.toPay")} value={s ? `${s.approvedCount} · ${formatMoney(s.approvedAmount)}` : ""} icon={Send} tone="info" />
        <StatCard index={2} loading={!s} label={t("wd.paidThisMonth")} value={s ? formatMoney(s.paidThisMonth) : ""} icon={Banknote} tone="secondary" />
        <StatCard index={3} loading={!s} label={t("wd.totalBalance")} value={s ? formatMoney(s.totalBalance) : ""} icon={Wallet} tone="accent"
          hint={s ? t("wd.lastCredited", { period: s.lastCreditedPeriod || "—", count: s.linkedCustomers }) : undefined} />
      </div>

      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }}
            tabs={TABS.map((x) => ({ value: x, label: x ? t(`status.${x}`) : t("common.all") }))} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("wd.searchPlaceholder")}
            value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
        </div>
        <DataTable rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={Wallet}
          emptyTitle={t("pen.noWithdrawals")} columns={[
            { key: "withdrawalNumber", header: t("pen.number"), render: (r) => <span className="mono">{r.withdrawalNumber}</span> },
            { key: "customerName", header: t("common.customer"), render: (r) => <>
              <div>{r.customerName}</div>
              <div className="text-xs text-muted mono">{r.pensionId || r.customerCode}</div>
            </> },
            { key: "amount", header: t("common.amount"), align: "right", render: (r) => <strong>{formatMoney(r.amount)}</strong> },
            { key: "bank", header: t("pen.toAccount"), render: (r) => <><div>{r.bankName}</div><div className="text-xs mono">{r.accountNumber}</div></> },
            { key: "requestedAt", header: t("pen.requestedOn"), render: (r) => <>
              <div>{formatDateTime(r.requestedAt)}</div>
              {r.note && <div className="text-xs text-muted">{r.note}</div>}
            </> },
            { key: "status", header: t("common.status"), render: (r) => <>
              <StatusBadge status={r.status} />
              {r.rejectionReason && <div className="text-xs text-muted">{r.rejectionReason}</div>}
            </> },
            { key: "paid", header: t("pen.paidOn"), render: (r) => r.paidAt
              ? <><div>{formatDate(r.paidAt)}</div><div className="text-xs mono">{r.reference}</div></> : "—" },
            { key: "actions", header: t("common.actions"), render: (r) => (
              <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
                {r.status === "Pending" && <>
                  <Button size="sm" icon={CheckCircle2} onClick={() => setApproving(r)}>{t("wd.approve")}</Button>
                  <Button size="sm" variant="ghost" icon={XCircle} onClick={() => setRejecting(r)}>{t("wd.reject")}</Button>
                </>}
                {r.status === "Approved" && (
                  <Button size="sm" icon={Send} onClick={() => { setReference(""); setPaying(r); }}>{t("adm.markPaid")}</Button>
                )}
                <Button size="sm" variant="ghost" icon={History} aria-label={t("pen.ledger")}
                  onClick={() => setLedgerOf({ id: r.customerId, name: r.customerName })}>{t("common.history")}</Button>
              </div>
            ) },
          ]} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>

      <ConfirmDialog open={!!approving} title={t("wd.approve")} loading={busy}
        message={approving ? t("wd.approveConfirm", { number: approving.withdrawalNumber, amount: formatMoney(approving.amount), name: approving.customerName }) : ""}
        onCancel={() => setApproving(null)} onConfirm={() => run(() => adminApi.approveWithdrawal(approving.id), { onSuccess: done })} />

      <ReasonDialog open={!!rejecting} title={t("wd.reject")} confirmLabel={t("wd.reject")} loading={busy}
        onCancel={() => setRejecting(null)} onConfirm={(reason) => run(() => adminApi.rejectWithdrawal(rejecting.id, reason), { onSuccess: done })} />

      <Modal open={!!paying} onClose={() => setPaying(null)} title={t("adm.markPaid")} closeDisabled={busy}
        footer={<>
          <Button variant="outline" onClick={() => setPaying(null)} disabled={busy}>{t("common.cancel")}</Button>
          <Button loading={busy} disabled={reference.trim().length < 4}
            onClick={() => run(() => adminApi.markWithdrawalPaid(paying.id, reference.trim()), { onSuccess: done })}>{t("adm.markPaid")}</Button>
        </>}>
        {paying && (
          <div className="stack">
            <p className="text-muted">{paying.withdrawalNumber} — {paying.customerName} · {paying.bankName} {paying.accountNumber} · <strong>{formatMoney(paying.amount)}</strong></p>
            <Input label={t("adm.payoutRef")} required value={reference} onChange={(e) => setReference(e.target.value)} autoFocus />
          </div>
        )}
      </Modal>

      <Modal open={crediting} onClose={() => setCrediting(false)} title={t("wd.creditMonth")} closeDisabled={busy}
        footer={<>
          <Button variant="outline" onClick={() => setCrediting(false)} disabled={busy}>{t("common.cancel")}</Button>
          <Button icon={CalendarPlus} loading={busy} onClick={() => run(() => adminApi.creditPensionMonth(Number(period.year), Number(period.month)),
            { onSuccess: () => { setCrediting(false); stats.reload(); list.reload(); } })}>{t("wd.creditNow")}</Button>
        </>}>
        <div className="stack">
          <p className="text-muted">{t("wd.creditHelp")}</p>
          <div className="form-grid">
            <Select label={t("common.month")} value={period.month} onChange={(e) => setPeriod((p) => ({ ...p, month: e.target.value }))} options={months} />
            <Select label={t("common.year")} value={period.year} onChange={(e) => setPeriod((p) => ({ ...p, year: e.target.value }))} options={years} />
          </div>
        </div>
      </Modal>

      <LedgerModal customer={ledgerOf} onClose={() => setLedgerOf(null)} />
    </div>
  );
}
