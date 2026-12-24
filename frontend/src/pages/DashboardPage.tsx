import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link } from 'react-router-dom';
import {
  AlertTriangle,
  ArrowRight,
  Briefcase,
  CheckCircle2,
  Clock,
  FileDown,
  FilterX,
  FolderPlus,
  RotateCcw,
  Trash2,
  Wallet,
} from 'lucide-react';
import { CASE_STAGES, type CaseStage } from '../api/cases';
import {
  type DashboardResponse,
  clearAllData,
  getDashboard,
  resetDemoData,
} from '../api/dashboard';
import { exportOcrPdfUrl } from '../api/exports';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

const STAGE_COLORS: Record<CaseStage, { bar: string; badge: string; dot: string }> = {
  Intake: {
    bar: 'bg-sky-500 hover:bg-sky-600',
    badge: 'bg-sky-50 text-sky-700 ring-1 ring-sky-600/20',
    dot: 'bg-sky-500',
  },
  Investigation: {
    bar: 'bg-amber-500 hover:bg-amber-600',
    badge: 'bg-amber-50 text-amber-800 ring-1 ring-amber-600/20',
    dot: 'bg-amber-500',
  },
  Negotiation: {
    bar: 'bg-indigo-500 hover:bg-indigo-600',
    badge: 'bg-indigo-50 text-indigo-700 ring-1 ring-indigo-600/20',
    dot: 'bg-indigo-500',
  },
  Arbitration: {
    bar: 'bg-rose-500 hover:bg-rose-600',
    badge: 'bg-rose-50 text-rose-700 ring-1 ring-rose-600/20',
    dot: 'bg-rose-500',
  },
  Closed: {
    bar: 'bg-emerald-500 hover:bg-emerald-600',
    badge: 'bg-emerald-50 text-emerald-700 ring-1 ring-emerald-600/20',
    dot: 'bg-emerald-500',
  },
};

function formatCurrency(amount: number | null): string {
  if (amount === null || amount === undefined) return '—';
  return `¥${amount.toLocaleString('en-US', { minimumFractionDigits: 0, maximumFractionDigits: 2 })}`;
}

export function DashboardPage() {
  const { isEditor } = useAuth();
  const { lang, t } = useI18n();

  const [dashboard, setDashboard] = useState<DashboardResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [selectedStage, setSelectedStage] = useState<CaseStage | null>(null);
  const [confirmAction, setConfirmAction] = useState<'reset' | 'clear' | null>(null);
  const [busyAction, setBusyAction] = useState(false);

  const loadDashboard = useCallback(async () => {
    try {
      const data = await getDashboard();
      setDashboard(data);
    } catch {
      setDashboard(null);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadDashboard();
  }, [loadDashboard]);

  const stageCounts = useMemo(() => {
    const map = new Map<CaseStage, number>();
    for (const s of CASE_STAGES) {
      map.set(s, 0);
    }
    if (dashboard) {
      for (const item of dashboard.stageDistribution) {
        map.set(item.stage, item.count);
      }
    }
    return map;
  }, [dashboard]);

  const totalCases = dashboard?.cases.length ?? 0;

  const filteredCases = useMemo(() => {
    if (!dashboard) return [];
    if (!selectedStage) return dashboard.cases;
    return dashboard.cases.filter((c) => c.stage === selectedStage);
  }, [dashboard, selectedStage]);

  const handleStageClick = (stage: CaseStage) => {
    setSelectedStage((prev) => (prev === stage ? null : stage));
  };

  const handleConfirmDemoAction = async () => {
    if (!confirmAction) return;
    setBusyAction(true);
    try {
      if (confirmAction === 'reset') {
        await resetDemoData();
      } else {
        await clearAllData();
      }
      setSelectedStage(null);
      await loadDashboard();
    } finally {
      setBusyAction(false);
      setConfirmAction(null);
    }
  };

  const formatCountdown = (daysUntil: number | null) => {
    if (daysUntil === null) return '';
    if (daysUntil < 0) {
      return `${t.dashboard.overduePrefix} ${Math.abs(daysUntil)} ${t.dashboard.daysLeftSuffix}`;
    }
    if (daysUntil === 0) {
      return t.dashboard.dueToday;
    }
    return lang === 'zh'
      ? `${t.dashboard.daysLeftPrefix} ${daysUntil} ${t.dashboard.daysLeftSuffix}`
      : `${daysUntil}${t.dashboard.daysLeftSuffix}`;
  };

  return (
    <div className="max-w-6xl space-y-6">
      {/* Header & Actions */}
      <div className="flex flex-wrap items-start justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-900">{t.dashboard.title}</h1>
          <p className="mt-1 text-sm text-slate-500">{t.dashboard.subtitle}</p>
        </div>

        {isEditor && (
          <div className="flex flex-wrap items-center gap-2">
            <button
              type="button"
              data-testid="btn-reset-demo"
              onClick={() => setConfirmAction('reset')}
              className="inline-flex items-center gap-1.5 rounded-xl border border-slate-200 bg-white px-3.5 py-2 text-xs font-medium text-slate-700 shadow-xs hover:bg-slate-50 transition-colors cursor-pointer"
            >
              <RotateCcw className="h-3.5 w-3.5 text-slate-500" />
              <span>{t.dashboard.resetDemoBtn}</span>
            </button>
            <button
              type="button"
              data-testid="btn-clear-demo"
              onClick={() => setConfirmAction('clear')}
              className="inline-flex items-center gap-1.5 rounded-xl border border-red-200 bg-white px-3.5 py-2 text-xs font-medium text-red-700 shadow-xs hover:bg-red-50 transition-colors cursor-pointer"
            >
              <Trash2 className="h-3.5 w-3.5" />
              <span>{t.dashboard.clearAllBtn}</span>
            </button>
            <Link
              to="/cases/new"
              className="inline-flex items-center gap-2 rounded-xl bg-slate-900 px-4 py-2 text-xs font-medium text-white shadow-xs hover:bg-slate-800 transition-colors"
            >
              <FolderPlus className="h-4 w-4" />
              <span>{t.dashboard.newCaseBtn}</span>
            </Link>
          </div>
        )}
      </div>

      {/* 4 KPI Cards */}
      <div className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
        <div
          data-testid="kpi-active-cases"
          className="rounded-2xl border border-slate-200 bg-white p-5 shadow-xs"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-medium text-slate-500">{t.dashboard.kpiActiveCases}</span>
            <Briefcase className="h-4 w-4 text-slate-400" />
          </div>
          <div className="mt-2 text-3xl font-bold text-slate-900">
            {loading ? '—' : (dashboard?.activeCasesCount ?? 0)}
          </div>
          <div className="mt-1 text-xs text-slate-500">{t.dashboard.kpiActiveCasesSub}</div>
        </div>

        <div
          data-testid="kpi-urgent-deadlines"
          className={`rounded-2xl border p-5 shadow-xs ${
            (dashboard?.urgentDeadlinesCount ?? 0) > 0
              ? 'border-red-200 bg-red-50/70'
              : 'border-slate-200 bg-white'
          }`}
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-medium text-red-700">{t.dashboard.kpiUrgentDeadlines}</span>
            <AlertTriangle className="h-4 w-4 text-red-600" />
          </div>
          <div className="mt-2 text-3xl font-bold text-red-700">
            {loading ? '—' : (dashboard?.urgentDeadlinesCount ?? 0)}
          </div>
          <div className="mt-1 text-xs text-red-600/80">{t.dashboard.kpiUrgentDeadlinesSub}</div>
        </div>

        <div
          data-testid="kpi-closed-this-year"
          className="rounded-2xl border border-slate-200 bg-white p-5 shadow-xs"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-medium text-slate-500">{t.dashboard.kpiClosedThisYear}</span>
            <CheckCircle2 className="h-4 w-4 text-emerald-500" />
          </div>
          <div className="mt-2 text-3xl font-bold text-slate-900">
            {loading ? '—' : (dashboard?.closedThisYearCount ?? 0)}
          </div>
          <div className="mt-1 text-xs text-slate-500">{t.dashboard.kpiClosedThisYearSub}</div>
        </div>

        <div
          data-testid="kpi-total-severance"
          className="rounded-2xl border border-slate-200 bg-white p-5 shadow-xs"
        >
          <div className="flex items-center justify-between">
            <span className="text-xs font-medium text-slate-500">{t.dashboard.kpiTotalSeverance}</span>
            <Wallet className="h-4 w-4 text-slate-400" />
          </div>
          <div className="mt-2 text-2xl font-bold text-slate-900 truncate">
            {loading ? '—' : formatCurrency(dashboard?.totalActiveEstimatedSeverance ?? 0)}
          </div>
          <div className="mt-1 text-xs text-slate-500">{t.dashboard.kpiTotalSeveranceSub}</div>
        </div>
      </div>

      {/* Interactive 5-Stage Horizontal Distribution Bar */}
      <section className="rounded-2xl border border-slate-200 bg-white p-5 shadow-xs space-y-4">
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="text-sm font-semibold text-slate-900">{t.dashboard.stageBarTitle}</h2>
            <p className="text-xs text-slate-500">{t.dashboard.stageBarHint}</p>
          </div>
          {selectedStage && (
            <div className="flex items-center gap-2" data-testid="active-stage-filter">
              <span className="inline-flex items-center gap-1.5 rounded-full bg-slate-900 px-3 py-1 text-xs font-medium text-white">
                <span>
                  {t.dashboard.activeFilterPrefix}
                  {t.stages[selectedStage]}
                </span>
              </span>
              <button
                type="button"
                data-testid="clear-stage-filter"
                onClick={() => setSelectedStage(null)}
                className="inline-flex items-center gap-1 rounded-full border border-slate-200 bg-white px-2.5 py-1 text-xs font-medium text-slate-600 hover:bg-slate-100 cursor-pointer"
              >
                <FilterX className="h-3.5 w-3.5" />
                <span>{t.dashboard.clearFilterBtn}</span>
              </button>
            </div>
          )}
        </div>

        {/* Horizontal proportional bar */}
        <div className="flex h-3.5 w-full overflow-hidden rounded-full bg-slate-100">
          {CASE_STAGES.map((stage) => {
            const count = stageCounts.get(stage) ?? 0;
            if (count === 0 || totalCases === 0) return null;
            const pct = (count / totalCases) * 100;
            const isActive = selectedStage === stage;
            const isDimmed = selectedStage !== null && !isActive;
            return (
              <button
                key={stage}
                type="button"
                title={`${t.stages[stage]}: ${count}`}
                onClick={() => handleStageClick(stage)}
                style={{ width: `${pct}%` }}
                className={`h-full transition-all cursor-pointer ${STAGE_COLORS[stage].bar} ${
                  isDimmed ? 'opacity-35' : 'opacity-100'
                }`}
                aria-label={`${t.stages[stage]} (${count})`}
              />
            );
          })}
        </div>

        {/* Clickable 5-stage selector pills */}
        <div className="grid grid-cols-2 gap-2 sm:grid-cols-5">
          {CASE_STAGES.map((stage) => {
            const count = stageCounts.get(stage) ?? 0;
            const isSelected = selectedStage === stage;
            return (
              <button
                key={stage}
                type="button"
                data-testid={`stage-bar-${stage}`}
                onClick={() => handleStageClick(stage)}
                className={`flex items-center justify-between rounded-xl border px-3 py-2 text-left text-xs font-medium transition-all cursor-pointer ${
                  isSelected
                    ? 'border-slate-900 bg-slate-900 text-white shadow-xs'
                    : 'border-slate-200 bg-slate-50/70 text-slate-700 hover:border-slate-300 hover:bg-slate-100'
                }`}
              >
                <span className="flex items-center gap-2 truncate">
                  <span
                    className={`h-2.5 w-2.5 shrink-0 rounded-full ${
                      isSelected ? 'bg-white' : STAGE_COLORS[stage].dot
                    }`}
                  />
                  <span className="truncate">{t.stages[stage]}</span>
                </span>
                <span
                  className={`ml-2 rounded-md px-1.5 py-0.5 text-[11px] font-semibold ${
                    isSelected ? 'bg-white/20 text-white' : 'bg-white text-slate-900'
                  }`}
                >
                  {count}
                </span>
              </button>
            );
          })}
        </div>
      </section>

      {/* Cases Table */}
      <div className="overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-xs">
        {loading ? (
          <div className="p-10 text-center text-sm text-slate-500">{t.dashboard.loading}</div>
        ) : filteredCases.length === 0 ? (
          <div className="p-10 text-center text-sm text-slate-500">
            {selectedStage ? t.dashboard.emptyFiltered : t.dashboard.empty}
          </div>
        ) : (
          <div className="overflow-x-auto">
            <table className="min-w-full divide-y divide-slate-200 text-sm">
              <thead className="bg-slate-50 text-left text-xs font-medium uppercase tracking-wider text-slate-500">
                <tr>
                  <th className="px-5 py-3">{t.dashboard.colCaseNo}</th>
                  <th className="px-5 py-3">{t.dashboard.colEmployee}</th>
                  <th className="px-5 py-3">{t.dashboard.colCategory}</th>
                  <th className="px-5 py-3">{t.dashboard.colStage}</th>
                  <th className="px-5 py-3">{t.dashboard.colDeadline}</th>
                  <th className="px-5 py-3">{t.dashboard.colSeverance}</th>
                  <th className="px-5 py-3 text-right">{t.dashboard.colActions}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {filteredCases.map((c) => (
                  <tr
                    key={c.id}
                    className={`transition-colors ${
                      c.isUrgentDeadline ? 'bg-red-50/30 hover:bg-red-50/60' : 'hover:bg-slate-50/80'
                    }`}
                  >
                    <td className="px-5 py-3.5 font-mono text-xs font-semibold text-slate-900">
                      <Link to={`/cases/${c.id}`} className="hover:underline">
                        {c.caseNo}
                      </Link>
                    </td>
                    <td className="px-5 py-3.5">
                      <div className="font-medium text-slate-900">{c.employeeName}</div>
                      <div className="text-xs text-slate-500">
                        {[c.department, c.employeeCode].filter(Boolean).join(' · ') || '—'}
                      </div>
                    </td>
                    <td className="px-5 py-3.5 text-xs text-slate-700">{t.categories[c.category]}</td>
                    <td className="px-5 py-3.5">
                      <span
                        className={`inline-flex items-center rounded-full px-2.5 py-0.5 text-xs font-medium ${STAGE_COLORS[c.stage].badge}`}
                      >
                        {t.stages[c.stage]}
                      </span>
                    </td>
                    <td className="px-5 py-3.5">
                      {c.keyDeadline ? (
                        <div className="flex flex-wrap items-center gap-1.5">
                          <span className="font-mono text-xs text-slate-700">{c.keyDeadline}</span>
                          {c.isUrgentDeadline && (
                            <span
                              data-testid="urgent-deadline-badge"
                              className="inline-flex items-center gap-1 rounded-full bg-red-100 px-2 py-0.5 text-[11px] font-semibold text-red-700 ring-1 ring-red-600/20"
                            >
                              <AlertTriangle className="h-3 w-3" />
                              <span>{formatCountdown(c.daysUntilDeadline)}</span>
                            </span>
                          )}
                        </div>
                      ) : (
                        <span className="text-xs text-slate-400">—</span>
                      )}
                    </td>
                    <td className="px-5 py-3.5 font-mono text-xs text-slate-800">
                      {formatCurrency(c.estimatedSeverance)}
                    </td>
                    <td className="px-5 py-3.5 text-right">
                      <div className="inline-flex items-center justify-end gap-2">
                        <Link
                          to={`/cases/${c.id}#timeline`}
                          className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-100 transition-colors"
                        >
                          <Clock className="h-3 w-3 text-slate-500" />
                          <span>{t.dashboard.timelineLink}</span>
                        </Link>
                        {c.hasChatScreenshots && (
                          <a
                            href={exportOcrPdfUrl(c.id, lang)}
                            target="_blank"
                            rel="noreferrer"
                            className="inline-flex items-center gap-1 rounded-lg border border-blue-200 bg-blue-50 px-2.5 py-1 text-xs font-medium text-blue-700 hover:bg-blue-100 transition-colors"
                          >
                            <FileDown className="h-3 w-3" />
                            <span>{t.dashboard.ocrPdfLink}</span>
                          </a>
                        )}
                        <Link
                          to={`/cases/${c.id}`}
                          className="inline-flex items-center gap-1 text-xs font-medium text-slate-700 hover:text-slate-900 pl-1"
                        >
                          <span>{t.dashboard.openWorkspace}</span>
                          <ArrowRight className="h-3.5 w-3.5" />
                        </Link>
                      </div>
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </div>

      {/* Confirmation Modal for Editor-only Demo Reset / Clear */}
      {confirmAction && isEditor && (
        <div
          role="dialog"
          aria-modal="true"
          className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/40 p-4 backdrop-blur-[1px]"
        >
          <div className="w-full max-w-md rounded-2xl border border-slate-200 bg-white p-6 shadow-xl space-y-4">
            <div className="flex items-start gap-3">
              <div
                className={`mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${
                  confirmAction === 'clear' ? 'bg-red-100 text-red-600' : 'bg-amber-100 text-amber-700'
                }`}
              >
                {confirmAction === 'clear' ? (
                  <Trash2 className="h-5 w-5" />
                ) : (
                  <RotateCcw className="h-5 w-5" />
                )}
              </div>
              <div>
                <h3 className="text-base font-semibold text-slate-900">
                  {confirmAction === 'reset'
                    ? t.dashboard.confirmResetTitle
                    : t.dashboard.confirmClearTitle}
                </h3>
                <p className="mt-1 text-sm text-slate-600">
                  {confirmAction === 'reset'
                    ? t.dashboard.confirmResetDesc
                    : t.dashboard.confirmClearDesc}
                </p>
              </div>
            </div>

            <div className="flex items-center justify-end gap-2 pt-2">
              <button
                type="button"
                disabled={busyAction}
                onClick={() => setConfirmAction(null)}
                className="rounded-xl border border-slate-200 bg-white px-4 py-2 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
              >
                {t.dashboard.cancelBtn}
              </button>
              <button
                type="button"
                data-testid="confirm-demo-action"
                disabled={busyAction}
                onClick={() => void handleConfirmDemoAction()}
                className={`rounded-xl px-4 py-2 text-xs font-medium text-white shadow-xs transition-colors cursor-pointer ${
                  confirmAction === 'clear'
                    ? 'bg-red-600 hover:bg-red-700'
                    : 'bg-slate-900 hover:bg-slate-800'
                }`}
              >
                {busyAction
                  ? t.dashboard.processing
                  : confirmAction === 'reset'
                    ? t.dashboard.confirmResetSubmit
                    : t.dashboard.confirmClearSubmit}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
