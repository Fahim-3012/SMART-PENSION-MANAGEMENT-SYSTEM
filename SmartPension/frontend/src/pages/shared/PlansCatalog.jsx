import { useEffect, useMemo, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { Calculator, CheckCircle2, GitCompare, Info, ShieldPlus, XCircle } from "lucide-react";
import { catalogApi } from "../../api/services";
import { getErrorMessage } from "../../api/client";
import { useApi, useDebounced } from "../../hooks/useApi";
import { useAuth } from "../../context/AuthContext";
import { useI18n } from "../../context/PreferencesContext";
import { Alert, Badge, Button, Card, EmptyState, ErrorState, Input, Modal, PageHeader, Select, SkeletonCards, Tabs } from "../../components/ui";
import { Facts, TypeIcon } from "../../components/insurance/Widgets";
import { lines, localized } from "../../lib/format";

const fromPremium = (p) => Math.max(p.minCoverage * p.baseRatePercent / 100, p.minAnnualPremium);

/** Premium calculator for one plan. Signed-in customers are quoted with their own date of birth. */
export function QuoteCalculator({ plan, dateOfBirth, askDob = false, onQuote, coverage: coverageProp, frequency: frequencyProp, onChange }) {
  const { t, formatMoney, formatNumber } = useI18n();
  const [coverage, setCoverage] = useState(coverageProp ?? plan.minCoverage);
  const [frequency, setFrequency] = useState(frequencyProp ?? plan.allowedFrequencies[0]);
  const [dob, setDob] = useState("1990-01-01");
  const [quote, setQuote] = useState(null);
  const [error, setError] = useState("");
  const c = useDebounced(coverage, 400);

  useEffect(() => { onChange?.({ coverage: Number(coverage), frequency }); }, [coverage, frequency]); // eslint-disable-line react-hooks/exhaustive-deps

  useEffect(() => {
    let active = true;
    const amount = Number(c);
    if (!amount || amount < plan.minCoverage || amount > plan.maxCoverage) {
      setQuote(null);
      setError(t("plan.coverageRange", { min: formatMoney(plan.minCoverage), max: formatMoney(plan.maxCoverage) }));
      return undefined;
    }
    catalogApi.quote({ planId: plan.id, coverageAmount: amount, paymentFrequency: frequency, dateOfBirth: askDob ? dob : dateOfBirth })
      .then((q) => { if (active) { setQuote(q); setError(""); onQuote?.(q); } })
      .catch((e) => { if (active) { setQuote(null); setError(getErrorMessage(e)); onQuote?.(null); } });
    return () => { active = false; };
  }, [c, frequency, dob, plan.id, dateOfBirth]); // eslint-disable-line react-hooks/exhaustive-deps

  const once = plan.durationMonths <= 12 && frequency === "Yearly" && plan.allowedFrequencies.length === 1;
  return (
    <div className="stack">
      <div className="form-grid">
        <Input label={t("plan.coverageAmount")} type="number" min={plan.minCoverage} max={plan.maxCoverage} step="1000" value={coverage}
          onChange={(e) => setCoverage(e.target.value)} hint={t("plan.coverageRange", { min: formatMoney(plan.minCoverage), max: formatMoney(plan.maxCoverage) })} />
        <Select label={t("plan.frequency")} value={frequency} onChange={(e) => setFrequency(e.target.value)}
          options={plan.allowedFrequencies.map((f) => ({ value: f, label: once ? t("freq.once") : t(`freq.${f}`) }))} />
        {askDob && <Input label={t("plan.dobForQuote")} type="date" value={dob} onChange={(e) => setDob(e.target.value)} />}
      </div>
      {error && <Alert tone="warning">{error}</Alert>}
      {quote && (
        <div className="card" style={{ padding: 16, background: "var(--c-secondary-50)", borderColor: "transparent" }}>
          <div className="row-between">
            <span className="fw-600">{t("plan.installment")}{once ? "" : ` (${t(`freq.${quote.frequency}`)})`}</span>
            <span className="stat-card__value">{formatMoney(quote.installmentAmount)}</span>
          </div>
          {once && <p className="text-sm text-muted">{t("plan.oneTime")}</p>}
          <Facts items={[
            [t("plan.baseAnnual"), formatMoney(quote.baseAnnualPremium)],
            quote.ageLoadingPercent > 0 && [t("plan.ageLoading"), `+${formatNumber(quote.ageLoadingPercent)}% (${t("plan.age")}: ${quote.age})`],
            quote.discountPercent > 0 && [t("plan.discount"), `−${formatNumber(quote.discountPercent)}%`],
            [t("plan.annual"), formatMoney(quote.annualPremium)],
            [t("plan.installments"), formatNumber(quote.totalInstallments)],
            [t("plan.totalPremium"), formatMoney(quote.totalPremium)],
          ]} />
        </div>
      )}
    </div>
  );
}

function durationText(t, months) {
  return months % 12 === 0 && months >= 12 ? `${months / 12} ${months === 12 ? "year" : "years"}` : t("common.months", { n: months });
}

/** Full plan description. */
export function PlanDetails({ plan }) {
  const { t, lang, formatMoney, formatNumber } = useI18n();
  return (
    <div className="stack">
      <p className="text-muted">{plan.description}</p>
      <Facts items={[
        [t("plan.coverage"), t("plan.coverageRange", { min: formatMoney(plan.minCoverage), max: formatMoney(plan.maxCoverage) })],
        [t("plan.duration"), durationText(t, plan.durationMonths)],
        [t("plan.eligibility"), `${t("plan.ages", { min: plan.minAge, max: plan.maxAge })}${plan.eligibility ? ` · ${plan.eligibility}` : ""}`],
        [t("plan.waiting"), t("common.days", { n: plan.waitingPeriodDays })],
        [t("plan.deductible"), formatMoney(plan.deductible)],
        [t("plan.claimPct"), `${formatNumber(plan.claimCoveragePercent)}%`],
        [t("plan.lateFee"), `${formatNumber(plan.lateFeePercent)}% · ${t("plan.grace")}: ${t("common.days", { n: plan.gracePeriodDays })}`],
        [t("plan.frequencies"), plan.allowedFrequencies.map((f) => t(`freq.${f}`)).join(", ")],
      ]} />
      <div className="grid grid-2">
        <div>
          <h3 className="card__title">{t("plan.covered")}</h3>
          <ul className="stack-sm" style={{ listStyle: "none", padding: 0 }}>
            {lines(plan.coverageDetails).map((l) => <li key={l} className="row" style={{ gap: 8 }}><CheckCircle2 size={16} color="var(--c-success)" aria-hidden />{l}</li>)}
          </ul>
        </div>
        <div>
          <h3 className="card__title">{t("plan.exclusions")}</h3>
          <ul className="stack-sm" style={{ listStyle: "none", padding: 0 }}>
            {lines(plan.exclusions).map((l) => <li key={l} className="row" style={{ gap: 8 }}><XCircle size={16} color="var(--c-danger)" aria-hidden />{l}</li>)}
          </ul>
        </div>
      </div>
      {plan.terms && (
        <details>
          <summary className="fw-600">{t("plan.terms")}</summary>
          <ul className="text-sm text-muted">{lines(plan.terms).map((l) => <li key={l}>{l}</li>)}</ul>
        </details>
      )}
      <span className="text-xs text-muted">{localized({ n: plan.typeName, nBn: plan.typeNameBn }, "n", lang)} · {plan.code}</span>
    </div>
  );
}

/**
 * Browse, filter, compare and quote insurance plans.
 * mode: public (visitors), customer or agent — decides where "Apply" goes.
 */
export default function PlansCatalog({ mode = "customer" }) {
  const { t, lang, formatMoney, formatNumber } = useI18n();
  const { user } = useAuth();
  const [params] = useSearchParams();
  const forCustomer = params.get("customerId");
  const [type, setType] = useState("");
  const [search, setSearch] = useState("");
  const [selected, setSelected] = useState([]);
  const [detail, setDetail] = useState(null);
  const [comparing, setComparing] = useState(false);
  const q = useDebounced(search);
  const types = useApi(() => catalogApi.types(), []);
  const plans = useApi(() => catalogApi.plans({ type, search: q }), [type, q]);

  const applyTo = (p) => (mode === "public" ? "/login" : `${mode === "agent" ? "/agent" : "/app"}/plans/${p.id}/apply${forCustomer ? `?customerId=${forCustomer}` : ""}`);
  const toggle = (p) => setSelected((s) => (s.some((x) => x.id === p.id) ? s.filter((x) => x.id !== p.id) : s.length >= 3 ? s : [...s, p]));
  const tabs = useMemo(() => [{ value: "", label: t("plan.allTypes") }, ...(types.data || []).map((x) => ({ value: x.code, label: localized(x, "name", lang) }))], [types.data, lang, t]);

  return (
    <div className="stack-lg">
      <PageHeader title={t("plan.title")} subtitle={t("plan.sub")}
        actions={selected.length > 0 && <Button icon={GitCompare} onClick={() => setComparing(true)} disabled={selected.length < 2}>{t("plan.compareSel", { n: selected.length })}</Button>} />

      {types.data && (
        <div className="grid grid-3">
          {types.data.map((x) => (
            <button key={x.id} type="button" className="card card--hover" onClick={() => setType(type === x.code ? "" : x.code)}
              style={{ padding: 16, textAlign: "left", cursor: "pointer", borderColor: type === x.code ? "var(--c-secondary)" : undefined }} aria-pressed={type === x.code}>
              <div className="row" style={{ gap: 12 }}>
                <TypeIcon icon={x.icon} />
                <div>
                  <div className="fw-600">{localized(x, "name", lang)}</div>
                  <div className="text-xs text-muted">{localized(x, "description", lang)}</div>
                </div>
              </div>
            </button>
          ))}
        </div>
      )}

      <Card flush>
        <div className="toolbar">
          <Tabs value={type} onChange={setType} tabs={tabs} label={t("plan.title")} />
          <Input className="search" type="search" aria-label={t("common.search")} placeholder={t("common.searchPlaceholder")} value={search} onChange={(e) => setSearch(e.target.value)} />
        </div>
        <p className="text-sm text-muted" style={{ padding: "0 20px" }}><Info size={14} aria-hidden /> {t("plan.compareHint")}</p>
      </Card>

      {plans.error ? <Card><ErrorState error={plans.error} onRetry={plans.reload} /></Card>
        : !plans.data ? <SkeletonCards count={6} />
        : plans.data.length === 0 ? <Card><EmptyState icon={ShieldPlus} title={t("plan.empty")} /></Card> : (
          <div className="grid grid-3">
            {plans.data.map((p) => {
              const isSel = selected.some((x) => x.id === p.id);
              return (
                <article key={p.id} className="card card--hover" style={{ padding: 20, display: "flex", flexDirection: "column", gap: 12 }}>
                  <div className="row" style={{ gap: 12 }}>
                    <TypeIcon icon={p.typeIcon} />
                    <div className="grow">
                      <h3 className="card__title" style={{ margin: 0 }}>{localized(p, "name", lang)}</h3>
                      <div className="text-xs text-muted">{localized({ n: p.typeName, nBn: p.typeNameBn }, "n", lang)}</div>
                    </div>
                  </div>
                  <p className="text-sm text-muted" style={{ margin: 0 }}>{p.description}</p>
                  <div className="text-sm">
                    <div><strong>{t("plan.coverage")}:</strong> {formatMoney(p.minCoverage)} – {formatMoney(p.maxCoverage)}</div>
                    <div><strong>{t("plan.duration")}:</strong> {durationText(t, p.durationMonths)} · {t("plan.ages", { min: p.minAge, max: p.maxAge })}</div>
                    <div><strong>{t("plan.claimPct")}:</strong> {formatNumber(p.claimCoveragePercent)}% · {t("plan.deductible")}: {formatMoney(p.deductible)}</div>
                  </div>
                  <div className="row" style={{ gap: 6, flexWrap: "wrap" }}>
                    <Badge tone="accent">{t("plan.from", { amount: formatMoney(fromPremium(p)) })}</Badge>
                    {p.requiresNominee && <Badge tone="info">{t("plan.nomineeRequired")}</Badge>}
                    {p.ageRated && <Badge tone="neutral">{t("plan.ageRated")}</Badge>}
                  </div>
                  <span className="grow" />
                  <label className="checkbox text-sm">
                    <input type="checkbox" checked={isSel} onChange={() => toggle(p)} disabled={!isSel && selected.length >= 3} />
                    <span>{t("plan.compare")}</span>
                  </label>
                  <div className="row" style={{ gap: 8 }}>
                    <Button variant="outline" icon={Calculator} onClick={() => setDetail(p)}>{t("plan.details")}</Button>
                    <Button to={applyTo(p)} icon={ShieldPlus}>{mode === "public" ? t("plan.signInToApply") : t("plan.apply")}</Button>
                  </div>
                </article>
              );
            })}
          </div>
        )}

      <Modal open={!!detail} onClose={() => setDetail(null)} title={detail ? localized(detail, "name", lang) : ""} size="lg"
        footer={detail && <Button to={applyTo(detail)} icon={ShieldPlus}>{mode === "public" ? t("plan.signInToApply") : t("plan.apply")}</Button>}>
        {detail && (
          <div className="stack-lg">
            <PlanDetails plan={detail} />
            <Card title={t("plan.quoteTitle")} subtitle={t("plan.quoteSub")}>
              <QuoteCalculator plan={detail} askDob={mode !== "customer" || !user} />
            </Card>
          </div>
        )}
      </Modal>

      <Modal open={comparing} onClose={() => setComparing(false)} title={t("plan.compareTitle")} size="lg">
        <div className="table-wrap">
          <table className="table">
            <thead>
              <tr><th scope="col" /> {selected.map((p) => <th key={p.id} scope="col">{localized(p, "name", lang)}</th>)}</tr>
            </thead>
            <tbody>
              {[
                [t("common.type"), (p) => localized({ n: p.typeName, nBn: p.typeNameBn }, "n", lang)],
                [t("plan.coverage"), (p) => `${formatMoney(p.minCoverage)} – ${formatMoney(p.maxCoverage)}`],
                [t("plan.from", { amount: "" }).trim(), (p) => formatMoney(fromPremium(p))],
                [t("plan.duration"), (p) => durationText(t, p.durationMonths)],
                [t("plan.eligibility"), (p) => t("plan.ages", { min: p.minAge, max: p.maxAge })],
                [t("plan.waiting"), (p) => t("common.days", { n: p.waitingPeriodDays })],
                [t("plan.deductible"), (p) => formatMoney(p.deductible)],
                [t("plan.claimPct"), (p) => `${formatNumber(p.claimCoveragePercent)}%`],
                [t("plan.frequencies"), (p) => p.allowedFrequencies.map((f) => t(`freq.${f}`)).join(", ")],
                [t("plan.covered"), (p) => lines(p.coverageDetails).join(" · ")],
                [t("plan.exclusions"), (p) => lines(p.exclusions).join(" · ")],
                [t("plan.nomineeRequired"), (p) => (p.requiresNominee ? t("common.yes") : t("common.no"))],
              ].map(([label, get]) => (
                <tr key={label}><th scope="row" className="text-sm">{label}</th>{selected.map((p) => <td key={p.id} className="text-sm">{get(p)}</td>)}</tr>
              ))}
              <tr><th scope="row" />{selected.map((p) => <td key={p.id}><Button size="sm" to={applyTo(p)}>{t("plan.apply")}</Button></td>)}</tr>
            </tbody>
          </table>
        </div>
      </Modal>
    </div>
  );
}
