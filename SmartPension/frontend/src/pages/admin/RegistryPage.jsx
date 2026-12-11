import { useMemo, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { CheckCircle2, Database, Download, FileCheck2, FileUp, Power, UserCheck, UserX } from "lucide-react";
import { adminApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import {
  Alert, Badge, Button, Card, ConfirmDialog, DataTable, Input, PageHeader, Pagination, Select, StatCard, Tabs,
} from "../../components/ui";
import { PENSION_TYPES } from "../../lib/format";

function ImportCard({ onImported }) {
  const { t, formatNumber } = useI18n();
  const toast = useToast();
  const fileRef = useRef(null);
  const [file, setFile] = useState(null);
  const [result, setResult] = useState(null);
  const [busy, setBusy] = useState(null); // "check" | "import" | "template"
  const [confirm, setConfirm] = useState(false);

  const run = async (dryRun) => {
    setBusy(dryRun ? "check" : "import");
    try {
      const res = await adminApi.importRegistry(file, dryRun);
      setResult(res);
      if (!dryRun) {
        toast.success(t("reg.imported", { created: formatNumber(res.created), updated: formatNumber(res.updated) }));
        onImported();
      }
    } catch (e) {
      toast.error(getErrorMessage(e));
    } finally {
      setBusy(null);
      setConfirm(false);
    }
  };

  const template = async () => {
    setBusy("template");
    try { await adminApi.registryTemplate(); } catch (e) { toast.error(getErrorMessage(e)); } finally { setBusy(null); }
  };

  return (
    <Card title={t("reg.importTitle")} subtitle={t("reg.importSub")}
      actions={<Button variant="ghost" size="sm" icon={Download} loading={busy === "template"} onClick={template}>{t("reg.template")}</Button>}>
      <div className="stack">
        <div className="row">
          <input ref={fileRef} type="file" accept=".csv,text/csv" hidden
            onChange={(e) => { setFile(e.target.files?.[0] || null); setResult(null); e.target.value = ""; }} />
          <Button variant="outline" icon={FileUp} onClick={() => fileRef.current?.click()} disabled={!!busy}>{t("reg.chooseFile")}</Button>
          <span className="text-sm text-muted">{file ? `${file.name} · ${Math.ceil(file.size / 1024)} KB` : t("reg.noFile")}</span>
        </div>
        <div className="row">
          <Button variant="secondary" icon={FileCheck2} disabled={!file || !!busy} loading={busy === "check"} onClick={() => run(true)}>{t("reg.check")}</Button>
          <Button icon={Database} disabled={!file || !!busy} loading={busy === "import"} onClick={() => setConfirm(true)}>{t("reg.import")}</Button>
        </div>
        <p className="text-xs text-muted">{t("reg.columns")}</p>

        {result && (
          <div className="stack-sm">
            <Alert tone={result.withErrors ? "warning" : "success"} title={result.dryRun ? t("reg.checkResult") : t("reg.importResult")}>
              {t("reg.summary", {
                rows: formatNumber(result.rows), created: formatNumber(result.created), updated: formatNumber(result.updated),
                unchanged: formatNumber(result.unchanged), errors: formatNumber(result.withErrors),
              })}
              {result.dryRun && !result.withErrors && <div className="mt-2">{t("reg.readyToImport")}</div>}
            </Alert>
            {result.errors.length > 0 && (
              <div className="card" style={{ maxHeight: 280, overflow: "auto" }}>
                <DataTable
                  rowKey={(r) => `${r.line}-${r.pensionId}`}
                  rows={result.errors}
                  columns={[
                    { key: "line", header: t("reg.line"), align: "right" },
                    { key: "pensionId", header: t("plog.pensionId"), render: (r) => r.pensionId || "—" },
                    { key: "message", header: t("reg.problem") },
                  ]}
                />
              </div>
            )}
          </div>
        )}
      </div>
      <ConfirmDialog open={confirm} title={t("reg.import")} message={t("reg.importConfirm", { name: file?.name || "" })}
        loading={busy === "import"} onCancel={() => setConfirm(false)} onConfirm={() => run(false)} />
    </Card>
  );
}

export default function RegistryPage() {
  const { t, formatMoney, formatDate, formatNumber, formatDateTime } = useI18n();
  const [status, setStatus] = useState("");
  const [search, setSearch] = useState("");
  const [pensionType, setPensionType] = useState("");
  const [page, setPage] = useState(1);
  const [sort, setSort] = useState({ key: "", desc: true });
  const [toggling, setToggling] = useState(null);
  const q = useDebounced(search);
  const pageSize = 20;
  const stats = useApi(() => adminApi.registryStats(), []);
  const list = useApi(() => adminApi.registry({ page, pageSize, status, search: q, pensionType, sortBy: sort.key, sortDesc: sort.desc }),
    [page, status, q, pensionType, sort.key, sort.desc]);
  const { busy, run } = useAction();
  const refresh = () => { stats.reload(); list.reload(); };
  const s = stats.data;

  const onSort = (key) => {
    const map = { fullName: "name", monthlyPensionAmount: "amount", pensionId: "pensionId" };
    const k = map[key];
    setSort((cur) => (cur.key === k ? { key: k, desc: !cur.desc } : { key: k, desc: false }));
    setPage(1);
  };
  const shownSort = useMemo(() => {
    const back = { name: "fullName", amount: "monthlyPensionAmount", pensionId: "pensionId" };
    return sort.key ? { key: back[sort.key], desc: sort.desc } : null;
  }, [sort]);

  const columns = [
    { key: "pensionId", header: t("plog.pensionId"), sortable: true, render: (r) => <span className="mono fw-600">{r.pensionId}</span> },
    { key: "fullName", header: t("common.name"), sortable: true, render: (r) => <><div className="fw-600">{r.fullName}</div><div className="text-xs text-muted mono">NID {r.nidNumber}{r.employeeId ? ` · ${r.employeeId}` : ""}</div></> },
    { key: "dateOfBirth", header: t("auth.dob"), render: (r) => formatDate(r.dateOfBirth) },
    { key: "pensionType", header: t("common.type"), render: (r) => <><div>{t(`pensionType.${r.pensionType}`)}</div><div className="text-xs text-muted">{r.formerOrganization}</div></> },
    { key: "monthlyPensionAmount", header: t("reg.monthly"), sortable: true, align: "right", render: (r) => formatMoney(r.monthlyPensionAmount) },
    { key: "state", header: t("common.status"), render: (r) => !r.isActive ? <Badge tone="neutral">{t("reg.inactive")}</Badge>
      : r.claimedByCustomerId ? <><Badge tone="success">{t("reg.claimed")}</Badge><div className="text-xs text-muted">{r.customerCode} · {formatDateTime(r.claimedAt)}</div></>
      : <Badge tone="warning">{t("reg.unclaimed")}</Badge> },
    { key: "actions", header: t("common.actions"), render: (r) => (
      <div className="row" style={{ gap: 4 }}>
        {r.claimedByCustomerId && <Link to={`/admin/customers/${r.claimedByCustomerId}`} className="btn btn--ghost btn--sm">{t("common.view")}</Link>}
        <Button size="sm" variant="ghost" iconOnly icon={Power} aria-label={`${r.isActive ? t("adm.deactivate") : t("adm.activate")} ${r.pensionId}`} onClick={() => setToggling(r)} />
      </div>
    ) },
  ];

  return (
    <div className="stack-lg">
      <PageHeader title={t("reg.title")} subtitle={t("reg.sub")} />

      <div className="grid grid-4">
        <StatCard index={0} label={t("reg.total")} value={s ? formatNumber(s.total) : "—"} loading={!s} icon={Database}
          hint={s?.lastImportAt ? t("reg.lastImport", { date: formatDateTime(s.lastImportAt) }) : undefined} />
        <StatCard index={1} label={t("reg.claimed")} value={s ? formatNumber(s.claimed) : "—"} loading={!s} icon={UserCheck} tone="secondary" />
        <StatCard index={2} label={t("reg.unclaimed")} value={s ? formatNumber(s.unclaimed) : "—"} loading={!s} icon={CheckCircle2} tone="accent" />
        <StatCard index={3} label={t("reg.inactive")} value={s ? formatNumber(s.inactive) : "—"} loading={!s} icon={UserX} tone="danger" />
      </div>

      <ImportCard onImported={() => { setPage(1); refresh(); }} />

      <Card flush>
        <div className="toolbar">
          <Tabs value={status} onChange={(v) => { setStatus(v); setPage(1); }} tabs={[
            { value: "", label: t("common.all") },
            { value: "unclaimed", label: t("reg.unclaimed") },
            { value: "claimed", label: t("reg.claimed") },
            { value: "inactive", label: t("reg.inactive") },
          ]} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("reg.searchPh")} value={search}
            onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
          <Select aria-label={t("common.type")} value={pensionType} onChange={(e) => { setPensionType(e.target.value); setPage(1); }} placeholder={t("common.all")}
            options={PENSION_TYPES.map((p) => ({ value: p, label: t(`pensionType.${p}`) }))} />
        </div>
        <DataTable columns={columns} rows={list.data?.items} loading={list.loading} error={list.error} onRetry={list.reload}
          sort={shownSort} onSort={onSort} emptyIcon={Database} emptyTitle={t("reg.empty")} emptyMessage={t("reg.emptyMsg")} />
        <Pagination page={page} pageSize={pageSize} total={list.data?.total} onChange={setPage} />
      </Card>

      <ConfirmDialog open={!!toggling} title={toggling?.isActive ? t("adm.deactivate") : t("adm.activate")}
        message={toggling ? `${toggling.pensionId} — ${toggling.fullName}. ${toggling.isActive ? t("reg.deactivateNote") : ""}` : ""}
        tone={toggling?.isActive ? "danger" : "secondary"} loading={busy} onCancel={() => setToggling(null)}
        onConfirm={() => run(() => adminApi.toggleRecord(toggling.id), { onSuccess: () => { setToggling(null); refresh(); } })} />
    </div>
  );
}
