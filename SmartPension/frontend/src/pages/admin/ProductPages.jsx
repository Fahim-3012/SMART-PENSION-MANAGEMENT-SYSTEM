import { useState } from "react";
import { LayoutGrid, Pencil, Plus, Power, ShieldPlus, Trash2 } from "lucide-react";
import { adminApi } from "../../api/services";
import { getErrorMessage, getFieldErrors } from "../../api/client";
import { useApi } from "../../hooks/useApi";
import { useAction } from "../../hooks/useAction";
import { useI18n } from "../../context/PreferencesContext";
import { useToast } from "../../context/ToastContext";
import { Badge, Button, Card, Checkbox, ConfirmDialog, DataTable, Input, Modal, PageHeader, Select, Textarea } from "../../components/ui";
import { TypeIcon } from "../../components/insurance/Widgets";
import { FREQUENCIES, ICON_CHOICES, localized } from "../../lib/format";

const blankType = { code: "", name: "", nameBn: "", description: "", descriptionBn: "", icon: "Shield", insuredItemLabel: "", claimCategories: "General", isActive: true, sortOrder: 10 };

export function InsuranceTypesPage() {
  const { t, lang } = useI18n();
  const toast = useToast();
  const list = useApi(() => adminApi.types(), []);
  const { busy, run } = useAction();
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(blankType);
  const [errors, setErrors] = useState({});
  const [deleting, setDeleting] = useState(null);
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e?.target ? e.target.value : e }));

  const open = (x) => {
    setEditing(x || "new");
    setErrors({});
    setForm(x ? { ...x, claimCategories: x.claimCategories.join(", "), nameBn: x.nameBn || "", descriptionBn: x.descriptionBn || "", insuredItemLabel: x.insuredItemLabel || "" } : blankType);
  };
  const save = async () => {
    try {
      const body = { ...form, sortOrder: Number(form.sortOrder) || 0 };
      if (editing === "new") await adminApi.createType(body); else await adminApi.updateType(editing.id, body);
      toast.success(t("adm.done")); setEditing(null); list.reload();
    } catch (e) { setErrors(getFieldErrors(e)); toast.error(getErrorMessage(e)); }
  };

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.insuranceTypes")} subtitle={t("adm.typesSub")} actions={<Button icon={Plus} onClick={() => open(null)}>{t("adm.addType")}</Button>} />
      <Card flush>
        <DataTable rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={LayoutGrid} columns={[
          { key: "name", header: t("common.name"), render: (r) => <div className="row" style={{ gap: 10 }}><TypeIcon icon={r.icon} size={16} /><div><div className="fw-600">{localized(r, "name", lang)}</div><div className="text-xs text-muted mono">{r.code}</div></div></div> },
          { key: "description", header: t("common.description"), render: (r) => <span className="text-sm">{r.description}</span> },
          { key: "claimCategories", header: t("adm.claimCategories"), render: (r) => <span className="text-xs">{r.claimCategories.join(", ")}</span> },
          { key: "planCount", header: t("adm.plans"), align: "right" },
          { key: "isActive", header: t("common.status"), render: (r) => <Badge tone={r.isActive ? "success" : "neutral"}>{r.isActive ? t("common.active") : t("common.inactive")}</Badge> },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              <Button size="sm" variant="ghost" icon={Pencil} onClick={() => open(r)}>{t("common.edit")}</Button>
              <Button size="sm" variant="ghost" icon={Power} loading={busy} onClick={() => run(() => adminApi.toggleType(r.id), { onSuccess: list.reload })}>{r.isActive ? t("common.deactivate") : t("common.activate")}</Button>
              {r.planCount === 0 && <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setDeleting(r)}>{t("common.delete")}</Button>}
            </div>
          ) },
        ]} />
      </Card>
      <Modal open={!!editing} onClose={() => setEditing(null)} title={editing === "new" ? t("adm.addType") : t("adm.editType")} size="lg"
        footer={<><Button variant="outline" onClick={() => setEditing(null)}>{t("common.cancel")}</Button><Button onClick={save}>{t("common.save")}</Button></>}>
        <div className="form-grid">
          <Input label={t("common.code")} required value={form.code} onChange={(e) => setForm((f) => ({ ...f, code: e.target.value.toUpperCase() }))} error={errors.code} />
          <Select label={t("adm.icon")} value={form.icon} onChange={set("icon")} options={ICON_CHOICES.map((i) => ({ value: i, label: i }))} />
          <Input label={`${t("common.name")} (EN)`} required value={form.name} onChange={set("name")} error={errors.name} />
          <Input label={`${t("common.name")} (BN)`} value={form.nameBn} onChange={set("nameBn")} lang="bn" />
          <Textarea label={`${t("common.description")} (EN)`} required rows={2} value={form.description} onChange={set("description")} error={errors.description} />
          <Textarea label={`${t("common.description")} (BN)`} rows={2} value={form.descriptionBn} onChange={set("descriptionBn")} lang="bn" />
          <Input label={t("adm.insuredItemLabel")} value={form.insuredItemLabel} onChange={set("insuredItemLabel")} />
          <Input label={t("adm.claimCategories")} required value={form.claimCategories} onChange={set("claimCategories")} error={errors.claimCategories} />
          <Input label={t("adm.sortOrder")} type="number" value={form.sortOrder} onChange={set("sortOrder")} />
          <Checkbox label={t("common.active")} checked={form.isActive} onChange={(v) => setForm((f) => ({ ...f, isActive: v }))} />
        </div>
      </Modal>
      <ConfirmDialog open={!!deleting} title={deleting ? t("adm.deleteConfirm", { name: deleting.name }) : ""} tone="danger" loading={busy}
        onCancel={() => setDeleting(null)} onConfirm={() => run(() => adminApi.deleteType(deleting.id), { onSuccess: () => { setDeleting(null); list.reload(); } })} />
    </div>
  );
}

const blankPlan = {
  insuranceTypeId: "", code: "", name: "", nameBn: "", description: "", coverageDetails: "", exclusions: "", terms: "", eligibility: "",
  minCoverage: 100000, maxCoverage: 1000000, baseRatePercent: 1, minAnnualPremium: 1000, durationMonths: 12, minAge: 18, maxAge: 65,
  ageRated: false, waitingPeriodDays: 0, gracePeriodDays: 30, lateFeePercent: 2, deductible: 0, claimCoveragePercent: 100,
  allowedFrequencies: ["Monthly", "Quarterly", "Yearly"], requiresNominee: false, isActive: true,
};
const NUMERIC = ["insuranceTypeId", "minCoverage", "maxCoverage", "baseRatePercent", "minAnnualPremium", "durationMonths", "minAge", "maxAge",
  "waitingPeriodDays", "gracePeriodDays", "lateFeePercent", "deductible", "claimCoveragePercent"];

export function AdminPlansPage() {
  const { t, lang, formatMoney, formatNumber } = useI18n();
  const toast = useToast();
  const [typeId, setTypeId] = useState("");
  const list = useApi(() => adminApi.plans({ typeId }), [typeId]);
  const types = useApi(() => adminApi.types(), []);
  const { busy, run } = useAction();
  const [editing, setEditing] = useState(null);
  const [form, setForm] = useState(blankPlan);
  const [errors, setErrors] = useState({});
  const [deleting, setDeleting] = useState(null);
  const set = (k) => (e) => setForm((f) => ({ ...f, [k]: e?.target ? e.target.value : e }));

  const open = (p) => {
    setEditing(p || "new");
    setErrors({});
    setForm(p ? { ...blankPlan, ...p, nameBn: p.nameBn || "", insuranceTypeId: String(p.insuranceTypeId) } : { ...blankPlan, insuranceTypeId: typeId || "" });
  };
  const save = async () => {
    const body = { ...form };
    for (const k of NUMERIC) body[k] = Number(body[k]);
    try {
      if (editing === "new") await adminApi.createPlan(body); else await adminApi.updatePlan(editing.id, body);
      toast.success(t("adm.done")); setEditing(null); list.reload();
    } catch (e) { setErrors(getFieldErrors(e)); toast.error(getErrorMessage(e)); }
  };
  const toggleFreq = (f) => setForm((x) => ({ ...x, allowedFrequencies: x.allowedFrequencies.includes(f) ? x.allowedFrequencies.filter((y) => y !== f) : [...x.allowedFrequencies, f] }));

  return (
    <div className="stack-lg">
      <PageHeader title={t("nav.adminPlans")} subtitle={t("adm.plansSub")} actions={<Button icon={Plus} onClick={() => open(null)}>{t("adm.addPlan")}</Button>} />
      <Card flush>
        <div className="toolbar">
          <Select aria-label={t("common.type")} value={typeId} onChange={(e) => setTypeId(e.target.value)} placeholder={t("plan.allTypes")}
            options={(types.data || []).map((x) => ({ value: String(x.id), label: localized(x, "name", lang) }))} />
        </div>
        <DataTable rows={list.data} loading={list.loading} error={list.error} onRetry={list.reload} emptyIcon={ShieldPlus} columns={[
          { key: "name", header: t("common.plan"), render: (r) => <div className="row" style={{ gap: 10 }}><TypeIcon icon={r.typeIcon} size={16} /><div><div className="fw-600">{localized(r, "name", lang)}</div><div className="text-xs text-muted mono">{r.code} · {r.typeName}</div></div></div> },
          { key: "coverage", header: t("plan.coverage"), render: (r) => <span className="text-sm">{formatMoney(r.minCoverage)} – {formatMoney(r.maxCoverage)}</span> },
          { key: "baseRatePercent", header: t("adm.baseRate"), align: "right", render: (r) => `${formatNumber(r.baseRatePercent)}%` },
          { key: "durationMonths", header: t("plan.duration"), align: "right", render: (r) => t("common.months", { n: r.durationMonths }) },
          { key: "rules", header: t("adm.planRules"), render: (r) => <span className="text-xs">{t("plan.ages", { min: r.minAge, max: r.maxAge })} · {t("plan.waiting")}: {r.waitingPeriodDays} · {formatNumber(r.claimCoveragePercent)}% − {formatMoney(r.deductible)}</span> },
          { key: "policyCount", header: t("nav.policies"), align: "right" },
          { key: "isActive", header: t("common.status"), render: (r) => <Badge tone={r.isActive ? "success" : "neutral"}>{r.isActive ? t("common.active") : t("common.inactive")}</Badge> },
          { key: "actions", header: t("common.actions"), render: (r) => (
            <div className="row" style={{ gap: 6 }}>
              <Button size="sm" variant="ghost" icon={Pencil} onClick={() => open(r)}>{t("common.edit")}</Button>
              <Button size="sm" variant="ghost" icon={Power} loading={busy} onClick={() => run(() => adminApi.togglePlan(r.id), { onSuccess: list.reload })}>{r.isActive ? t("common.deactivate") : t("common.activate")}</Button>
              {r.policyCount === 0 && <Button size="sm" variant="ghost" icon={Trash2} onClick={() => setDeleting(r)}>{t("common.delete")}</Button>}
            </div>
          ) },
        ]} />
      </Card>
      <Modal open={!!editing} onClose={() => setEditing(null)} title={editing === "new" ? t("adm.addPlan") : t("adm.editPlan")} size="lg"
        footer={<><Button variant="outline" onClick={() => setEditing(null)}>{t("common.cancel")}</Button><Button onClick={save}>{t("common.save")}</Button></>}>
        <div className="stack-lg">
          <section className="stack">
            <h3 className="card__title">{t("adm.planBasics")}</h3>
            <div className="form-grid">
              <Select label={t("common.type")} required value={form.insuranceTypeId} onChange={set("insuranceTypeId")} error={errors.insuranceTypeId} placeholder={t("auth.select")}
                options={(types.data || []).map((x) => ({ value: String(x.id), label: x.name }))} />
              <Input label={t("common.code")} required value={form.code} onChange={(e) => setForm((f) => ({ ...f, code: e.target.value.toUpperCase() }))} error={errors.code} />
              <Input label={`${t("common.name")} (EN)`} required value={form.name} onChange={set("name")} error={errors.name} />
              <Input label={`${t("common.name")} (BN)`} value={form.nameBn} onChange={set("nameBn")} lang="bn" />
            </div>
            <Textarea label={t("common.description")} required rows={2} value={form.description} onChange={set("description")} error={errors.description} />
          </section>
          <section className="stack">
            <h3 className="card__title">{t("adm.planPricing")}</h3>
            <div className="form-grid">
              <Input label={t("adm.minCoverage")} type="number" value={form.minCoverage} onChange={set("minCoverage")} error={errors.minCoverage} />
              <Input label={t("adm.maxCoverage")} type="number" value={form.maxCoverage} onChange={set("maxCoverage")} error={errors.maxCoverage} />
              <Input label={t("adm.baseRate")} type="number" step="0.001" value={form.baseRatePercent} onChange={set("baseRatePercent")} error={errors.baseRatePercent} />
              <Input label={t("adm.minPremium")} type="number" value={form.minAnnualPremium} onChange={set("minAnnualPremium")} />
              <Input label={t("adm.durationMonths")} type="number" value={form.durationMonths} onChange={set("durationMonths")} error={errors.durationMonths} />
              <div className="field">
                <span className="field__label">{t("plan.frequencies")}</span>
                <div className="row">{FREQUENCIES.map((f) => <Checkbox key={f} label={t(`freq.${f}`)} checked={form.allowedFrequencies.includes(f)} onChange={() => toggleFreq(f)} />)}</div>
                {errors.allowedFrequencies && <span className="field__error">{errors.allowedFrequencies}</span>}
              </div>
            </div>
          </section>
          <section className="stack">
            <h3 className="card__title">{t("adm.planRules")}</h3>
            <div className="form-grid">
              <Input label={t("adm.minAge")} type="number" value={form.minAge} onChange={set("minAge")} />
              <Input label={t("adm.maxAge")} type="number" value={form.maxAge} onChange={set("maxAge")} error={errors.maxAge} />
              <Input label={t("adm.waitingDays")} type="number" value={form.waitingPeriodDays} onChange={set("waitingPeriodDays")} />
              <Input label={t("adm.graceDays")} type="number" value={form.gracePeriodDays} onChange={set("gracePeriodDays")} />
              <Input label={t("adm.lateFeePct")} type="number" step="0.1" value={form.lateFeePercent} onChange={set("lateFeePercent")} />
              <Input label={t("adm.deductible")} type="number" value={form.deductible} onChange={set("deductible")} />
              <Input label={t("adm.claimPct")} type="number" value={form.claimCoveragePercent} onChange={set("claimCoveragePercent")} />
              <div className="stack-sm">
                <Checkbox label={t("adm.ageRated")} checked={form.ageRated} onChange={(v) => setForm((f) => ({ ...f, ageRated: v }))} />
                <Checkbox label={t("adm.requiresNominee")} checked={form.requiresNominee} onChange={(v) => setForm((f) => ({ ...f, requiresNominee: v }))} />
                <Checkbox label={t("common.active")} checked={form.isActive} onChange={(v) => setForm((f) => ({ ...f, isActive: v }))} />
              </div>
            </div>
          </section>
          <section className="stack">
            <h3 className="card__title">{t("adm.planText")}</h3>
            <Textarea label={t("plan.covered")} required rows={4} value={form.coverageDetails} onChange={set("coverageDetails")} error={errors.coverageDetails} hint={t("adm.onePerLine")} />
            <Textarea label={t("plan.exclusions")} rows={3} value={form.exclusions} onChange={set("exclusions")} hint={t("adm.onePerLine")} />
            <Textarea label={t("plan.eligibility")} rows={2} value={form.eligibility} onChange={set("eligibility")} />
            <Textarea label={t("plan.terms")} rows={4} value={form.terms} onChange={set("terms")} hint={t("adm.onePerLine")} />
          </section>
        </div>
      </Modal>
      <ConfirmDialog open={!!deleting} title={deleting ? t("adm.deleteConfirm", { name: deleting.name }) : ""} tone="danger" loading={busy}
        onCancel={() => setDeleting(null)} onConfirm={() => run(() => adminApi.deletePlan(deleting.id), { onSuccess: () => { setDeleting(null); list.reload(); } })} />
    </div>
  );
}
