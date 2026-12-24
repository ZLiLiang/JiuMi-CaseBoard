import { type FormEvent, useEffect, useMemo, useRef, useState } from 'react';
import { Calculator, CheckCircle2, Settings2, SlidersHorizontal } from 'lucide-react';
import { type CaseDetail, type CaseSummary, listCases } from '../api/cases';
import {
  FALLBACK_SEVERANCE_CONFIG,
  SEVERANCE_MODES,
  TENURE_ROUNDING_RULES,
  type SeveranceCalculationInput,
  type SeveranceConfig,
  type SeveranceMode,
  type TenureRoundingRule,
  backfillCaseSeverance,
  calculateSeveranceLocal,
  getSeveranceConfig,
  parseSeveranceSnapshot,
  updateSeveranceConfig,
} from '../api/severance';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

interface SeveranceCalculatorProps {
  mode: 'embedded' | 'standalone';
  caseDetail?: CaseDetail;
  onBackfilled?: (updated: CaseDetail) => void;
}

function formatCny(amount: number): string {
  const sign = amount < 0 ? '-' : '';
  const abs = Math.abs(amount);
  return `${sign}¥${abs.toLocaleString('en-US', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  })}`;
}

export function SeveranceCalculator({
  mode,
  caseDetail,
  onBackfilled,
}: SeveranceCalculatorProps) {
  const { isEditor } = useAuth();
  const { t } = useI18n();
  const s = t.severance;

  const initialSnapshot = useMemo(
    () => (mode === 'embedded' ? parseSeveranceSnapshot(caseDetail?.severanceSnapshotJson) : null),
    [mode, caseDetail?.severanceSnapshotJson],
  );

  const [config, setConfig] = useState<SeveranceConfig>(FALLBACK_SEVERANCE_CONFIG);
  const [configLoaded, setConfigLoaded] = useState(false);
  const initializedKeyRef = useRef<string | null>(null);

  // Global defaults panel state
  const [showDefaultsPanel, setShowDefaultsPanel] = useState(false);
  const [defWageCap, setDefWageCap] = useState(String(FALLBACK_SEVERANCE_CONFIG.localThreeTimesAvgWageCap));
  const [defRounding, setDefRounding] = useState<TenureRoundingRule>(FALLBACK_SEVERANCE_CONFIG.defaultRoundingRule);
  const [defApplyWageCap, setDefApplyWageCap] = useState(FALLBACK_SEVERANCE_CONFIG.defaultApplyWageCap);
  const [defApplyTwelveYearCap, setDefApplyTwelveYearCap] = useState(FALLBACK_SEVERANCE_CONFIG.defaultApplyTwelveYearCap);
  const [defApplyNoticePayCap, setDefApplyNoticePayCap] = useState(FALLBACK_SEVERANCE_CONFIG.defaultApplyNoticePayCap);
  const [savingDefaults, setSavingDefaults] = useState(false);
  const [defaultsNotice, setDefaultsNotice] = useState<string | null>(null);

  // Calculator form state (synchronously hydrated from snapshot if present)
  const [monthlyWage, setMonthlyWage] = useState(
    initialSnapshot ? String(initialSnapshot.input.monthlyWage) : '20000',
  );
  const [tenureYears, setTenureYears] = useState(
    initialSnapshot
      ? String(initialSnapshot.input.tenureYears)
      : caseDetail
        ? String(caseDetail.tenureYears)
        : '3',
  );
  const [calcMode, setCalcMode] = useState<SeveranceMode>(
    initialSnapshot ? initialSnapshot.input.mode : 'N',
  );
  const [customMultiplier, setCustomMultiplier] = useState(
    initialSnapshot?.input.customMultiplier != null
      ? String(initialSnapshot.input.customMultiplier)
      : '1.5',
  );
  const [roundingRule, setRoundingRule] = useState<TenureRoundingRule>(
    initialSnapshot ? initialSnapshot.input.roundingRule : 'StatutoryHalfYear',
  );
  const [wageCapOverride, setWageCapOverride] = useState(
    initialSnapshot ? String(initialSnapshot.input.threeTimesAvgWageCap) : '36000',
  );
  const [applyWageCap, setApplyWageCap] = useState(
    initialSnapshot ? initialSnapshot.input.applyWageCap : true,
  );
  const [applyTwelveYearCap, setApplyTwelveYearCap] = useState(
    initialSnapshot ? initialSnapshot.input.applyTwelveYearCap : true,
  );
  const [applyNoticePayCap, setApplyNoticePayCap] = useState(
    initialSnapshot ? initialSnapshot.input.applyNoticePayCap : false,
  );
  const [customAdjustment, setCustomAdjustment] = useState(
    initialSnapshot ? String(initialSnapshot.input.customAdjustment) : '0',
  );
  const [adjustmentNote, setAdjustmentNote] = useState(
    initialSnapshot?.input.adjustmentNote ?? '',
  );
  const [restoredSnapshot, setRestoredSnapshot] = useState(Boolean(initialSnapshot));

  // Standalone case selector
  const [cases, setCases] = useState<CaseSummary[]>([]);
  const [selectedCaseId, setSelectedCaseId] = useState<string>('');

  // Backfill status
  const [backfilling, setBackfilling] = useState(false);
  const [backfillMessage, setBackfillMessage] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  // Load global defaults on mount
  useEffect(() => {
    let active = true;
    getSeveranceConfig()
      .then((cfg) => {
        if (!active) return;
        setConfig(cfg);
        setDefWageCap(String(cfg.localThreeTimesAvgWageCap));
        setDefRounding(cfg.defaultRoundingRule);
        setDefApplyWageCap(cfg.defaultApplyWageCap);
        setDefApplyTwelveYearCap(cfg.defaultApplyTwelveYearCap);
        setDefApplyNoticePayCap(cfg.defaultApplyNoticePayCap);
        setConfigLoaded(true);
      })
      .catch(() => {
        if (!active) return;
        setConfigLoaded(true);
      });
    return () => {
      active = false;
    };
  }, []);

  // Load case list in standalone mode
  useEffect(() => {
    if (mode !== 'standalone') return;
    let active = true;
    listCases()
      .then((list) => {
        if (active) setCases(list);
      })
      .catch(() => {
        // ignore if unavailable
      });
    return () => {
      active = false;
    };
  }, [mode]);

  // Apply saved snapshot (embedded) or defaults once per case/session
  useEffect(() => {
    if (!configLoaded) return;
    const initKey = `${mode}:${caseDetail?.id ?? 'standalone'}:${caseDetail?.severanceSnapshotJson ?? ''}`;
    if (initializedKeyRef.current === initKey) return;
    initializedKeyRef.current = initKey;

    if (mode === 'embedded' && initialSnapshot) {
      const inp = initialSnapshot.input;
      setMonthlyWage(String(inp.monthlyWage));
      setTenureYears(String(inp.tenureYears));
      setCalcMode(inp.mode);
      if (inp.customMultiplier !== null && inp.customMultiplier !== undefined) {
        setCustomMultiplier(String(inp.customMultiplier));
      }
      setRoundingRule(inp.roundingRule);
      setWageCapOverride(String(inp.threeTimesAvgWageCap));
      setApplyWageCap(inp.applyWageCap);
      setApplyTwelveYearCap(inp.applyTwelveYearCap);
      setApplyNoticePayCap(inp.applyNoticePayCap);
      setCustomAdjustment(String(inp.customAdjustment));
      setAdjustmentNote(inp.adjustmentNote ?? '');
      setRestoredSnapshot(true);
      return;
    }

    setRestoredSnapshot(false);
    setRoundingRule(config.defaultRoundingRule);
    setWageCapOverride(String(config.localThreeTimesAvgWageCap));
    setApplyWageCap(config.defaultApplyWageCap);
    setApplyTwelveYearCap(config.defaultApplyTwelveYearCap);
    setApplyNoticePayCap(config.defaultApplyNoticePayCap);
    if (mode === 'embedded' && caseDetail) {
      setTenureYears(String(caseDetail.tenureYears));
    }
  }, [configLoaded, config, mode, caseDetail?.id, caseDetail?.tenureYears, caseDetail?.severanceSnapshotJson, initialSnapshot]);

  const calculationInput = useMemo<SeveranceCalculationInput>(() => {
    const parsedWage = Number(monthlyWage);
    const parsedTenure = Number(tenureYears);
    const parsedCap = Number(wageCapOverride);
    const parsedMult = Number(customMultiplier);
    const parsedAdj = Number(customAdjustment);

    return {
      monthlyWage: Number.isFinite(parsedWage) && parsedWage >= 0 ? parsedWage : 0,
      tenureYears: Number.isFinite(parsedTenure) && parsedTenure >= 0 ? parsedTenure : 0,
      mode: calcMode,
      customMultiplier:
        calcMode === 'Custom'
          ? Number.isFinite(parsedMult) && parsedMult >= 0
            ? parsedMult
            : 0
          : null,
      roundingRule,
      threeTimesAvgWageCap: Number.isFinite(parsedCap) && parsedCap >= 0 ? parsedCap : 0,
      applyWageCap,
      applyTwelveYearCap,
      applyNoticePayCap,
      customAdjustment: Number.isFinite(parsedAdj) ? parsedAdj : 0,
      adjustmentNote: adjustmentNote.trim() ? adjustmentNote.trim() : null,
    };
  }, [
    monthlyWage,
    tenureYears,
    calcMode,
    customMultiplier,
    roundingRule,
    wageCapOverride,
    applyWageCap,
    applyTwelveYearCap,
    applyNoticePayCap,
    customAdjustment,
    adjustmentNote,
  ]);

  const result = useMemo(() => calculateSeveranceLocal(calculationInput), [calculationInput]);

  async function handleSaveDefaults(e: FormEvent) {
    e.preventDefault();
    if (!isEditor) return;
    setErrorMessage(null);
    setDefaultsNotice(null);
    const parsedCap = Number(defWageCap);
    if (!Number.isFinite(parsedCap) || parsedCap <= 0) {
      setErrorMessage(s.errorGeneric);
      return;
    }

    setSavingDefaults(true);
    try {
      const updated = await updateSeveranceConfig({
        localThreeTimesAvgWageCap: parsedCap,
        defaultRoundingRule: defRounding,
        defaultApplyWageCap: defApplyWageCap,
        defaultApplyTwelveYearCap: defApplyTwelveYearCap,
        defaultApplyNoticePayCap: defApplyNoticePayCap,
      });
      setConfig(updated);
      setDefaultsNotice(s.defaultsSaved);
    } catch (err) {
      setErrorMessage(err instanceof Error ? err.message : s.errorGeneric);
    } finally {
      setSavingDefaults(false);
    }
  }

  function handleSelectStandaloneCase(value: string) {
    setSelectedCaseId(value);
    setBackfillMessage(null);
    if (!value) return;
    const found = cases.find((c) => String(c.id) === value);
    if (found) {
      setTenureYears(String(found.tenureYears));
    }
  }

  async function handleBackfill() {
    if (!isEditor) return;
    setErrorMessage(null);
    setBackfillMessage(null);

    const targetCaseId = mode === 'embedded' ? caseDetail?.id : Number(selectedCaseId);
    if (!targetCaseId || Number.isNaN(targetCaseId)) {
      setErrorMessage(s.backfillSelectCaseRequired);
      return;
    }

    setBackfilling(true);
    try {
      const response = await backfillCaseSeverance(targetCaseId, calculationInput);
      setBackfillMessage(s.backfillSuccess);
      onBackfilled?.(response.case);
    } catch (err) {
      setErrorMessage(err instanceof Error ? err.message : s.errorGeneric);
    } finally {
      setBackfilling(false);
    }
  }

  const idPrefix = mode === 'embedded' ? 'emb-sev' : 'std-sev';

  return (
    <section
      data-testid="severance-calculator-slot"
      className="rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-5"
    >
      {/* Header */}
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div>
          <div className="flex items-center gap-2">
            <Calculator className="h-4 w-4 text-emerald-600" />
            <h2 className="text-base font-semibold text-slate-900">
              {mode === 'embedded' ? s.embeddedTitle : s.title}
            </h2>
            {restoredSnapshot && (
              <span className="inline-flex items-center rounded-full bg-emerald-50 px-2 py-0.5 text-[11px] font-medium text-emerald-700 ring-1 ring-emerald-600/20">
                {s.restoredFromSnapshot}
              </span>
            )}
          </div>
          {mode === 'standalone' && (
            <p className="mt-1 text-xs text-slate-500">{s.subtitle}</p>
          )}
        </div>

        <button
          type="button"
          onClick={() => {
            setShowDefaultsPanel((v) => !v);
            setDefaultsNotice(null);
          }}
          className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
        >
          <Settings2 className="h-3.5 w-3.5 text-slate-500" />
          <span>{s.globalDefaultsBtn}</span>
        </button>
      </div>

      {/* Collapsible Global Defaults Panel */}
      {showDefaultsPanel && (
        <form
          onSubmit={handleSaveDefaults}
          className="rounded-xl border border-slate-200 bg-slate-50/90 p-4 space-y-3"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <div className="flex items-center gap-1.5 text-xs font-semibold text-slate-800">
              <SlidersHorizontal className="h-3.5 w-3.5 text-slate-500" />
              <span>{s.globalDefaultsTitle}</span>
            </div>
            {!isEditor && (
              <span className="text-[11px] text-slate-500">{s.globalDefaultsReadOnlyHint}</span>
            )}
          </div>

          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label
                htmlFor={`${idPrefix}-def-cap`}
                className="block text-xs font-medium text-slate-700"
              >
                {s.defaultWageCapLabel}
              </label>
              <input
                id={`${idPrefix}-def-cap`}
                type="number"
                step="any"
                min="1"
                disabled={!isEditor}
                value={defWageCap}
                onChange={(e) => setDefWageCap(e.target.value)}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm disabled:bg-slate-100 disabled:text-slate-500"
              />
            </div>

            <div>
              <label
                htmlFor={`${idPrefix}-def-rounding`}
                className="block text-xs font-medium text-slate-700"
              >
                {s.defaultRoundingLabel}
              </label>
              <select
                id={`${idPrefix}-def-rounding`}
                disabled={!isEditor}
                value={defRounding}
                onChange={(e) => setDefRounding(e.target.value as TenureRoundingRule)}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm disabled:bg-slate-100 disabled:text-slate-500"
              >
                {TENURE_ROUNDING_RULES.map((rule) => (
                  <option key={rule} value={rule}>
                    {s.roundingRules[rule]}
                  </option>
                ))}
              </select>
            </div>
          </div>

          <div className="flex flex-wrap gap-4 text-xs text-slate-700">
            <label className="inline-flex items-center gap-2">
              <input
                type="checkbox"
                disabled={!isEditor}
                checked={defApplyWageCap}
                onChange={(e) => setDefApplyWageCap(e.target.checked)}
                className="rounded border-slate-300"
              />
              <span>{s.defaultApplyWageCap}</span>
            </label>
            <label className="inline-flex items-center gap-2">
              <input
                type="checkbox"
                disabled={!isEditor}
                checked={defApplyTwelveYearCap}
                onChange={(e) => setDefApplyTwelveYearCap(e.target.checked)}
                className="rounded border-slate-300"
              />
              <span>{s.defaultApplyTwelveYearCap}</span>
            </label>
            <label className="inline-flex items-center gap-2">
              <input
                type="checkbox"
                disabled={!isEditor}
                checked={defApplyNoticePayCap}
                onChange={(e) => setDefApplyNoticePayCap(e.target.checked)}
                className="rounded border-slate-300"
              />
              <span>{s.defaultApplyNoticePayCap}</span>
            </label>
          </div>

          <div className="flex items-center justify-between gap-2 pt-1">
            {defaultsNotice ? (
              <span className="inline-flex items-center gap-1 text-xs font-medium text-emerald-700">
                <CheckCircle2 className="h-3.5 w-3.5" />
                {defaultsNotice}
              </span>
            ) : (
              <span />
            )}

            {isEditor && (
              <button
                type="submit"
                disabled={savingDefaults}
                className="rounded-lg bg-slate-900 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-800 disabled:opacity-50 cursor-pointer"
              >
                {savingDefaults ? s.savingDefaults : s.saveDefaultsBtn}
              </button>
            )}
          </div>
        </form>
      )}

      {errorMessage && (
        <div
          role="alert"
          className="rounded-xl border border-red-200 bg-red-50 px-3.5 py-2.5 text-xs text-red-700"
        >
          {errorMessage}
        </div>
      )}

      {/* Main 2-column grid: Inputs (left) & Itemized Breakdown (right) */}
      <div className="grid grid-cols-1 gap-6 lg:grid-cols-12">
        {/* Left: Inputs */}
        <div className="lg:col-span-7 space-y-4">
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label
                htmlFor={`${idPrefix}-wage`}
                className="block text-xs font-medium text-slate-700"
              >
                {s.monthlyWageLabel}
              </label>
              <input
                id={`${idPrefix}-wage`}
                type="number"
                min="0"
                step="100"
                value={monthlyWage}
                onChange={(e) => setMonthlyWage(e.target.value)}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
              />
            </div>

            <div>
              <label
                htmlFor={`${idPrefix}-tenure`}
                className="block text-xs font-medium text-slate-700"
              >
                {s.tenureYearsLabel}
              </label>
              <input
                id={`${idPrefix}-tenure`}
                type="number"
                min="0"
                step="0.01"
                value={tenureYears}
                onChange={(e) => setTenureYears(e.target.value)}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
              />
            </div>
          </div>

          {/* Calculation Mode */}
          <div>
            <span className="block text-xs font-medium text-slate-700 mb-1.5">
              {s.modeLabel}
            </span>
            <div className="flex flex-wrap items-center gap-2">
              {SEVERANCE_MODES.map((m) => {
                const active = calcMode === m;
                return (
                  <button
                    key={m}
                    type="button"
                    aria-pressed={active}
                    onClick={() => setCalcMode(m)}
                    className={`rounded-lg px-3 py-1.5 text-xs font-medium transition-colors cursor-pointer ${
                      active
                        ? 'bg-slate-900 text-white shadow-xs'
                        : 'bg-slate-100 text-slate-700 hover:bg-slate-200'
                    }`}
                  >
                    {s.modes[m]}
                  </button>
                );
              })}

              {calcMode === 'Custom' && (
                <div className="flex items-center gap-1.5 ml-1">
                  <label
                    htmlFor={`${idPrefix}-custom-mult`}
                    className="text-xs text-slate-600"
                  >
                    {s.customMultiplierLabel}
                  </label>
                  <input
                    id={`${idPrefix}-custom-mult`}
                    type="number"
                    min="0"
                    step="0.1"
                    value={customMultiplier}
                    onChange={(e) => setCustomMultiplier(e.target.value)}
                    className="w-20 rounded-lg border border-slate-300 bg-white px-2 py-1 text-sm"
                  />
                </div>
              )}
            </div>
          </div>

          {/* Rounding Rule */}
          <div>
            <label
              htmlFor={`${idPrefix}-rounding`}
              className="block text-xs font-medium text-slate-700"
            >
              {s.roundingRuleLabel}
            </label>
            <select
              id={`${idPrefix}-rounding`}
              value={roundingRule}
              onChange={(e) => setRoundingRule(e.target.value as TenureRoundingRule)}
              className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
            >
              {TENURE_ROUNDING_RULES.map((rule) => (
                <option key={rule} value={rule}>
                  {s.roundingRules[rule]}
                </option>
              ))}
            </select>
          </div>

          {/* Independent Cap Toggles */}
          <div className="rounded-xl border border-slate-200/80 bg-slate-50/70 p-3.5 space-y-2.5">
            <div className="text-xs font-medium text-slate-700">{s.capsSectionLabel}</div>

            <div className="flex flex-wrap items-center justify-between gap-2">
              <label className="inline-flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
                <input
                  type="checkbox"
                  checked={applyWageCap}
                  onChange={(e) => setApplyWageCap(e.target.checked)}
                  className="rounded border-slate-300"
                />
                <span>{s.wageCapToggle}</span>
              </label>

              <div className="flex items-center gap-1.5">
                <label
                  htmlFor={`${idPrefix}-cap-override`}
                  className="text-[11px] text-slate-500"
                >
                  {s.wageCapOverrideLabel}
                </label>
                <input
                  id={`${idPrefix}-cap-override`}
                  type="number"
                  min="0"
                  step="100"
                  value={wageCapOverride}
                  onChange={(e) => setWageCapOverride(e.target.value)}
                  className="w-28 rounded-md border border-slate-300 bg-white px-2 py-1 text-xs"
                />
              </div>
            </div>

            <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
              <input
                type="checkbox"
                checked={applyTwelveYearCap}
                onChange={(e) => setApplyTwelveYearCap(e.target.checked)}
                className="rounded border-slate-300"
              />
              <span>{s.twelveYearCapToggle}</span>
            </label>

            <label className="flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
              <input
                type="checkbox"
                checked={applyNoticePayCap}
                onChange={(e) => setApplyNoticePayCap(e.target.checked)}
                className="rounded border-slate-300"
              />
              <span>{s.noticePayCapToggle}</span>
            </label>
          </div>

          {/* Custom Adjustment & Note */}
          <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
            <div>
              <label
                htmlFor={`${idPrefix}-adj`}
                className="block text-xs font-medium text-slate-700"
              >
                {s.customAdjustmentLabel}
              </label>
              <input
                id={`${idPrefix}-adj`}
                type="number"
                step="100"
                value={customAdjustment}
                onChange={(e) => setCustomAdjustment(e.target.value)}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
              />
            </div>

            <div>
              <label
                htmlFor={`${idPrefix}-adj-note`}
                className="block text-xs font-medium text-slate-700"
              >
                {s.adjustmentNoteLabel}
              </label>
              <input
                id={`${idPrefix}-adj-note`}
                type="text"
                value={adjustmentNote}
                onChange={(e) => setAdjustmentNote(e.target.value)}
                placeholder={s.adjustmentNotePlaceholder}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-sm"
              />
            </div>
          </div>
        </div>

        {/* Right: Transparent Formula Breakdown & Backfill */}
        <div className="lg:col-span-5 flex flex-col justify-between rounded-xl border border-slate-200 bg-slate-50/70 p-4 space-y-4">
          <div className="space-y-3">
            <h3 className="text-xs font-semibold uppercase tracking-wider text-slate-500">
              {s.breakdownTitle}
            </h3>

            {/* Base Wage & Effective Tenure Summary */}
            <dl className="grid grid-cols-2 gap-2.5 rounded-lg bg-white p-3 border border-slate-200/80 text-xs">
              <div>
                <dt className="text-slate-500">{s.effectiveBaseWage}</dt>
                <dd className="mt-0.5 font-mono font-semibold text-slate-900">
                  {formatCny(result.effectiveBaseWage)}
                </dd>
                <span
                  className={`mt-1 inline-block rounded-full px-1.5 py-0.5 text-[10px] font-medium ${
                    result.wageCapApplied
                      ? 'bg-amber-100 text-amber-800'
                      : 'bg-slate-100 text-slate-600'
                  }`}
                >
                  {result.wageCapApplied ? s.wageCappedTag : s.wageUncappedTag}
                </span>
              </div>

              <div>
                <dt className="text-slate-500">{s.effectiveTenureN}</dt>
                <dd className="mt-0.5 font-mono font-semibold text-slate-900">
                  {result.effectiveTenureN}
                </dd>
                {result.twelveYearCapApplied && (
                  <span className="mt-1 inline-block rounded-full bg-amber-100 px-1.5 py-0.5 text-[10px] font-medium text-amber-800">
                    {s.twelveYearCappedTag}
                  </span>
                )}
              </div>
            </dl>

            {/* Itemized Formula Lines */}
            <div className="divide-y divide-slate-200/70 rounded-lg bg-white border border-slate-200/80 text-xs">
              <div className="flex items-center justify-between gap-2 px-3 py-2.5">
                <div className="min-w-0">
                  <div className="font-medium text-slate-800">{s.statutorySeverance}</div>
                  <div className="font-mono text-[11px] text-slate-500">
                    {result.breakdownItems[0]?.formula}
                  </div>
                </div>
                <span className="font-mono font-semibold text-slate-900 shrink-0">
                  {formatCny(result.statutorySeverance)}
                </span>
              </div>

              {result.mode === 'NPlusOne' && (
                <div className="flex items-center justify-between gap-2 px-3 py-2.5">
                  <div className="min-w-0">
                    <div className="flex items-center gap-1.5 font-medium text-slate-800">
                      <span>{s.noticePay}</span>
                      <span className="rounded-full bg-slate-100 px-1.5 py-0.5 text-[10px] text-slate-600">
                        {result.noticePayCapApplied ? s.noticePayCappedTag : s.noticePayUncappedTag}
                      </span>
                    </div>
                    <div className="font-mono text-[11px] text-slate-500">
                      {result.breakdownItems.find((i) => i.key === 'noticePay')?.formula}
                    </div>
                  </div>
                  <span className="font-mono font-semibold text-slate-900 shrink-0">
                    {formatCny(result.noticePay)}
                  </span>
                </div>
              )}

              {(result.customAdjustment !== 0 || result.adjustmentNote) && (
                <div className="flex items-center justify-between gap-2 px-3 py-2.5">
                  <div className="min-w-0">
                    <div className="font-medium text-slate-800">{s.customAdjustment}</div>
                    {result.adjustmentNote && (
                      <div className="text-[11px] text-slate-500 truncate">
                        {result.adjustmentNote}
                      </div>
                    )}
                  </div>
                  <span className="font-mono font-semibold text-slate-900 shrink-0">
                    {result.customAdjustment > 0 ? '+' : ''}
                    {formatCny(result.customAdjustment)}
                  </span>
                </div>
              )}
            </div>

            {/* Grand Total */}
            <div className="rounded-xl bg-slate-900 px-4 py-3 text-white flex items-center justify-between">
              <span className="text-xs font-medium text-slate-300">{s.grandTotal}</span>
              <span
                data-testid="severance-grand-total"
                className="font-mono text-lg font-bold tracking-tight"
              >
                {formatCny(result.grandTotal)}
              </span>
            </div>
          </div>

          {/* Backfill Controls (Editor-only) */}
          {isEditor && (
            <div className="pt-2 border-t border-slate-200/80 space-y-2.5">
              {mode === 'standalone' && (
                <div>
                  <label
                    htmlFor={`${idPrefix}-target-case`}
                    className="block text-xs font-medium text-slate-700"
                  >
                    {s.selectCaseLabel}
                  </label>
                  <select
                    id={`${idPrefix}-target-case`}
                    value={selectedCaseId}
                    onChange={(e) => handleSelectStandaloneCase(e.target.value)}
                    className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-xs"
                  >
                    <option value="">{s.selectCasePlaceholder}</option>
                    {cases.map((c) => (
                      <option key={c.id} value={c.id}>
                        {c.caseNo} · {c.employeeName} ({c.tenureYears})
                      </option>
                    ))}
                  </select>
                </div>
              )}

              <button
                type="button"
                disabled={backfilling || (mode === 'standalone' && !selectedCaseId)}
                onClick={() => void handleBackfill()}
                className="w-full inline-flex items-center justify-center gap-1.5 rounded-lg bg-emerald-700 px-4 py-2 text-xs font-semibold text-white hover:bg-emerald-800 disabled:opacity-50 disabled:cursor-not-allowed cursor-pointer"
              >
                <CheckCircle2 className="h-4 w-4" />
                <span>{backfilling ? s.backfilling : s.backfillBtn}</span>
              </button>

              {backfillMessage && (
                <p className="text-xs font-medium text-emerald-700 text-center">
                  {backfillMessage}
                </p>
              )}
            </div>
          )}
        </div>
      </div>
    </section>
  );
}
