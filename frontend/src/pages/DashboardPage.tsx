import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { AlertTriangle, ArrowRight, FolderPlus } from 'lucide-react';
import { type CaseSummary, getDeadlineUrgency, listCases } from '../api/cases';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

export function DashboardPage() {
  const { isEditor } = useAuth();
  const { t } = useI18n();
  const [cases, setCases] = useState<CaseSummary[]>([]);
  const [loading, setLoading] = useState(true);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const data = await listCases();
        if (!cancelled) setCases(data);
      } catch {
        if (!cancelled) setCases([]);
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  return (
    <div className="max-w-6xl space-y-6">
      <div className="flex flex-wrap items-center justify-between gap-4">
        <div>
          <h1 className="text-2xl font-semibold text-slate-900">{t.dashboard.title}</h1>
          <p className="mt-1 text-sm text-slate-500">{t.dashboard.subtitle}</p>
        </div>
        {isEditor && (
          <Link
            to="/cases/new"
            className="inline-flex items-center gap-2 rounded-xl bg-slate-900 px-4 py-2.5 text-sm font-medium text-white shadow-xs hover:bg-slate-800"
          >
            <FolderPlus className="h-4 w-4" />
            <span>{t.dashboard.newCaseBtn}</span>
          </Link>
        )}
      </div>

      <div className="overflow-hidden rounded-2xl border border-slate-200 bg-white shadow-xs">
        {loading ? (
          <div className="p-10 text-center text-sm text-slate-500">{t.dashboard.loading}</div>
        ) : cases.length === 0 ? (
          <div className="p-10 text-center text-sm text-slate-500">{t.dashboard.empty}</div>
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
                  <th className="px-5 py-3">{t.dashboard.colEvidence}</th>
                  <th className="px-5 py-3 text-right"></th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {cases.map((c) => {
                  const urgency = getDeadlineUrgency(c.keyDeadline, c.stage);
                  return (
                    <tr key={c.id} className="hover:bg-slate-50/80 transition-colors">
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
                      <td className="px-5 py-3.5 text-slate-700">{t.categories[c.category]}</td>
                      <td className="px-5 py-3.5">
                        <span className="inline-flex items-center rounded-full bg-slate-100 px-2.5 py-0.5 text-xs font-medium text-slate-700">
                          {t.stages[c.stage]}
                        </span>
                      </td>
                      <td className="px-5 py-3.5">
                        {c.keyDeadline ? (
                          <div className="flex items-center gap-1.5">
                            <span className="text-xs text-slate-700">{c.keyDeadline}</span>
                            {urgency && urgency.level !== 'normal' && (
                              <span
                                className={`inline-flex items-center gap-1 rounded-full px-2 py-0.5 text-[11px] font-medium ${
                                  urgency.level === 'overdue'
                                    ? 'bg-red-100 text-red-700'
                                    : 'bg-amber-100 text-amber-800'
                                }`}
                              >
                                <AlertTriangle className="h-3 w-3" />
                                {urgency.level === 'overdue'
                                  ? t.workspace.urgentOverdue
                                  : `${urgency.daysRemaining} ${t.workspace.urgentDaysLeft}`}
                              </span>
                            )}
                          </div>
                        ) : (
                          <span className="text-xs text-slate-400">—</span>
                        )}
                      </td>
                      <td className="px-5 py-3.5 text-xs text-slate-600">
                        {c.evidenceCount} / {c.chatScreenshotCount}
                      </td>
                      <td className="px-5 py-3.5 text-right">
                        <Link
                          to={`/cases/${c.id}`}
                          className="inline-flex items-center gap-1 text-xs font-medium text-slate-700 hover:text-slate-900"
                        >
                          <span>{t.dashboard.openWorkspace}</span>
                          <ArrowRight className="h-3.5 w-3.5" />
                        </Link>
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
        )}
      </div>
    </div>
  );
}
