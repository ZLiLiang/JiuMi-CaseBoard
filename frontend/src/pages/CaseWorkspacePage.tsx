import { type DragEvent, type FormEvent, useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  AlertTriangle,
  Archive,
  Calculator,
  Calendar,
  Check,
  Clock,
  Copy,
  Download,
  Edit3,
  Eye,
  FileArchive,
  FileText,
  Image as ImageIcon,
  Link2,
  MessageSquareText,
  Plus,
  ShieldCheck,
  Trash2,
  Upload,
} from 'lucide-react';
import {
  CASE_CATEGORIES,
  CASE_STAGES,
  type CaseCategory,
  type CaseDetail,
  type CaseStage,
  type EvidenceFile,
  type TimelineEvent,
  addTimelineEvent,
  archiveEvidence,
  deleteTimelineEvent,
  evidenceDownloadUrl,
  formatFileSize,
  getCase,
  getDeadlineUrgency,
  updateCase,
  updateCaseStage,
  updateTimelineEvent,
  uploadEvidence,
} from '../api/cases';
import { useAuth } from '../auth/AuthContext';
import { EvidencePreviewModal } from '../components/EvidencePreviewModal';
import { useI18n } from '../i18n/I18nContext';

function todayIso(): string {
  return new Date().toISOString().slice(0, 10);
}

export function CaseWorkspacePage() {
  const { id } = useParams();
  const caseId = Number(id);
  const { isEditor } = useAuth();
  const { t } = useI18n();

  const [caseDetail, setCaseDetail] = useState<CaseDetail | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [stageUpdating, setStageUpdating] = useState(false);

  // Case metadata edit mode
  const [editingMeta, setEditingMeta] = useState(false);
  const [metaName, setMetaName] = useState('');
  const [metaCode, setMetaCode] = useState('');
  const [metaTenure, setMetaTenure] = useState('0');
  const [metaDept, setMetaDept] = useState('');
  const [metaCategory, setMetaCategory] = useState<CaseCategory>('MutualSeparation');
  const [metaDeadline, setMetaDeadline] = useState('');
  const [metaSummary, setMetaSummary] = useState('');

  // Timeline form state
  const [showTimelineForm, setShowTimelineForm] = useState(false);
  const [editingEventId, setEditingEventId] = useState<number | null>(null);
  const [evDate, setEvDate] = useState(todayIso());
  const [evDesc, setEvDesc] = useState('');
  const [evLinkedId, setEvLinkedId] = useState<string>('');
  const [evUrgent, setEvUrgent] = useState(false);

  // Evidence upload & preview state
  const [uploading, setUploading] = useState(false);
  const [previewFile, setPreviewFile] = useState<EvidenceFile | null>(null);
  const [copiedHashId, setCopiedHashId] = useState<number | null>(null);
  const generalUploadRef = useRef<HTMLInputElement>(null);
  const chatUploadRef = useRef<HTMLInputElement>(null);

  const loadDetail = useCallback(async () => {
    if (!caseId || Number.isNaN(caseId)) {
      setError(t.workspace.notFound);
      setLoading(false);
      return;
    }
    try {
      const data = await getCase(caseId);
      setCaseDetail(data);
      setError(null);
    } catch {
      setError(t.workspace.notFound);
    } finally {
      setLoading(false);
    }
  }, [caseId, t.workspace.notFound]);

  useEffect(() => {
    void loadDetail();
  }, [loadDetail]);

  function startEditMeta() {
    if (!caseDetail) return;
    setMetaName(caseDetail.employeeName);
    setMetaCode(caseDetail.employeeCode);
    setMetaTenure(String(caseDetail.tenureYears));
    setMetaDept(caseDetail.department);
    setMetaCategory(caseDetail.category);
    setMetaDeadline(caseDetail.keyDeadline ?? '');
    setMetaSummary(caseDetail.summary);
    setEditingMeta(true);
  }

  async function handleSaveMeta(e: FormEvent) {
    e.preventDefault();
    if (!caseDetail) return;
    const updated = await updateCase(caseDetail.id, {
      employeeName: metaName.trim(),
      employeeCode: metaCode.trim(),
      tenureYears: Number(metaTenure) || 0,
      department: metaDept.trim(),
      category: metaCategory,
      stage: caseDetail.stage,
      keyDeadline: metaDeadline.trim() ? metaDeadline.trim() : null,
      summary: metaSummary.trim(),
    });
    setCaseDetail(updated);
    setEditingMeta(false);
  }

  async function handleStageChange(nextStage: CaseStage) {
    if (!caseDetail || !isEditor || caseDetail.stage === nextStage) return;
    setStageUpdating(true);
    try {
      await updateCaseStage(caseDetail.id, nextStage);
      setCaseDetail((prev) => (prev ? { ...prev, stage: nextStage } : prev));
    } finally {
      setStageUpdating(false);
    }
  }

  function openAddTimeline() {
    setEditingEventId(null);
    setEvDate(todayIso());
    setEvDesc('');
    setEvLinkedId('');
    setEvUrgent(false);
    setShowTimelineForm(true);
  }

  function openEditTimeline(item: TimelineEvent) {
    setEditingEventId(item.id);
    setEvDate(item.eventDate);
    setEvDesc(item.description);
    setEvLinkedId(item.linkedEvidenceId ? String(item.linkedEvidenceId) : '');
    setEvUrgent(item.isUrgent);
    setShowTimelineForm(true);
  }

  async function handleSaveTimeline(e: FormEvent) {
    e.preventDefault();
    if (!caseDetail || !evDesc.trim()) return;
    const payload = {
      eventDate: evDate,
      description: evDesc.trim(),
      linkedEvidenceId: evLinkedId ? Number(evLinkedId) : null,
      isUrgent: evUrgent,
    };

    if (editingEventId) {
      const updated = await updateTimelineEvent(caseDetail.id, editingEventId, payload);
      setCaseDetail((prev) =>
        prev
          ? {
              ...prev,
              timelineEvents: prev.timelineEvents
                .map((ev) => (ev.id === updated.id ? updated : ev))
                .sort((a, b) => a.eventDate.localeCompare(b.eventDate) || a.id - b.id),
            }
          : prev,
      );
    } else {
      const created = await addTimelineEvent(caseDetail.id, payload);
      setCaseDetail((prev) =>
        prev
          ? {
              ...prev,
              timelineEvents: [...prev.timelineEvents, created].sort(
                (a, b) => a.eventDate.localeCompare(b.eventDate) || a.id - b.id,
              ),
            }
          : prev,
      );
    }
    setShowTimelineForm(false);
  }

  async function handleDeleteTimeline(eventId: number) {
    if (!caseDetail) return;
    await deleteTimelineEvent(caseDetail.id, eventId);
    setCaseDetail((prev) =>
      prev
        ? { ...prev, timelineEvents: prev.timelineEvents.filter((ev) => ev.id !== eventId) }
        : prev,
    );
  }

  async function handleUploadFiles(files: File[], isChatScreenshot: boolean) {
    if (!caseDetail || files.length === 0) return;
    setUploading(true);
    setError(null);
    try {
      const added = await uploadEvidence(caseDetail.id, files, isChatScreenshot);
      setCaseDetail((prev) =>
        prev ? { ...prev, evidenceFiles: [...prev.evidenceFiles, ...added] } : prev,
      );
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Upload failed');
    } finally {
      setUploading(false);
    }
  }

  function handleEvidenceDrop(e: DragEvent<HTMLDivElement>) {
    e.preventDefault();
    if (!isEditor) return;
    const dropped = Array.from(e.dataTransfer.files);
    if (dropped.length > 0) {
      void handleUploadFiles(dropped, false);
    }
  }

  async function handleArchiveEvidence(evidenceId: number) {
    if (!caseDetail) return;
    await archiveEvidence(caseDetail.id, evidenceId);
    setCaseDetail((prev) =>
      prev
        ? { ...prev, evidenceFiles: prev.evidenceFiles.filter((e) => e.id !== evidenceId) }
        : prev,
    );
  }

  async function handleCopySha(ev: EvidenceFile) {
    try {
      await navigator.clipboard?.writeText(ev.sha256Hash);
    } catch {
      // ignore clipboard restrictions in headless tests
    }
    setCopiedHashId(ev.id);
    setTimeout(() => setCopiedHashId(null), 1800);
  }

  if (loading) {
    return <div className="p-8 text-sm text-slate-500">{t.workspace.loading}</div>;
  }

  if (!caseDetail) {
    return (
      <div className="max-w-3xl rounded-2xl border border-slate-200 bg-white p-8 shadow-xs">
        <p className="text-sm text-slate-700">{error ?? t.workspace.notFound}</p>
        <Link
          to="/"
          className="mt-4 inline-flex items-center text-sm font-medium text-slate-900 underline"
        >
          {t.workspace.backToDashboard}
        </Link>
      </div>
    );
  }

  const urgency = getDeadlineUrgency(caseDetail.keyDeadline, caseDetail.stage);

  return (
    <div className="max-w-6xl space-y-6">
      {/* Header Bar */}
      <header className="rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-4">
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="space-y-1">
            <div className="flex flex-wrap items-center gap-2.5">
              <span className="font-mono text-sm font-semibold text-slate-900 bg-slate-100 px-2.5 py-0.5 rounded-md">
                {caseDetail.caseNo}
              </span>
              <h1 className="text-xl font-semibold text-slate-900">{caseDetail.employeeName}</h1>
              {caseDetail.department && (
                <span className="text-sm text-slate-500">· {caseDetail.department}</span>
              )}
              {urgency && urgency.level !== 'normal' && (
                <span
                  data-testid="urgent-deadline-badge"
                  className={`inline-flex items-center gap-1 rounded-full px-2.5 py-0.5 text-xs font-semibold ${
                    urgency.level === 'overdue'
                      ? 'bg-red-100 text-red-700 ring-1 ring-red-600/20'
                      : 'bg-amber-100 text-amber-800 ring-1 ring-amber-600/20'
                  }`}
                >
                  <AlertTriangle className="h-3.5 w-3.5" />
                  <span>
                    {caseDetail.keyDeadline} ·{' '}
                    {urgency.level === 'overdue'
                      ? t.workspace.urgentOverdue
                      : `${urgency.daysRemaining} ${t.workspace.urgentDaysLeft}`}
                  </span>
                </span>
              )}
            </div>
            <div className="flex flex-wrap items-center gap-3 text-xs text-slate-500">
              <span>{t.categories[caseDetail.category]}</span>
              {caseDetail.employeeCode && <span>· {caseDetail.employeeCode}</span>}
              <span>
                · {t.intake.tenureYears}: {caseDetail.tenureYears}
              </span>
            </div>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            <Link
              to={`/cases/${caseDetail.id}/ocr`}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-2 text-xs font-medium text-slate-800 hover:bg-slate-50"
            >
              <MessageSquareText className="h-4 w-4 text-emerald-600" />
              <span>{t.workspace.ocrWorkbenchBtn}</span>
            </Link>

            {/* Slot for Ticket #6: Export Full Case ZIP */}
            <button
              type="button"
              disabled
              data-testid="export-zip-slot"
              title={t.workspace.exportZipComingSoon}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-slate-50 px-3 py-2 text-xs font-medium text-slate-400 cursor-not-allowed"
            >
              <FileArchive className="h-4 w-4" />
              <span>{t.workspace.exportZipBtn}</span>
            </button>
          </div>
        </div>

        {/* 5-Stage Switcher (Editor) or Read-Only Stage Badge (Viewer) */}
        <div className="pt-3 border-t border-slate-100 flex flex-wrap items-center gap-2">
          <span className="text-xs font-medium text-slate-500 mr-1">{t.workspace.stageLabel}:</span>
          {isEditor ? (
            <div className="flex flex-wrap gap-1.5" role="group" aria-label={t.workspace.stageLabel}>
              {CASE_STAGES.map((st) => {
                const active = caseDetail.stage === st;
                return (
                  <button
                    key={st}
                    type="button"
                    disabled={stageUpdating}
                    aria-pressed={active}
                    onClick={() => void handleStageChange(st)}
                    className={`rounded-lg px-3 py-1.5 text-xs font-medium transition-colors cursor-pointer ${
                      active
                        ? 'bg-slate-900 text-white shadow-xs'
                        : 'bg-slate-100 text-slate-600 hover:bg-slate-200'
                    }`}
                  >
                    {t.stages[st]}
                  </button>
                );
              })}
            </div>
          ) : (
            <span
              data-testid="readonly-stage-badge"
              className="inline-flex items-center rounded-full bg-slate-900 px-3 py-1 text-xs font-medium text-white"
            >
              {t.stages[caseDetail.stage]}
            </span>
          )}
        </div>
      </header>

      {error && (
        <div
          role="alert"
          className="rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-700"
        >
          {error}
        </div>
      )}

      {/* Row 2: Case Summary Card + Severance Calculator Placeholder Slot (Ticket #4) */}
      <div className="grid grid-cols-1 gap-6 lg:grid-cols-3">
        <section className="lg:col-span-2 rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-4">
          <div className="flex items-center justify-between">
            <h2 className="text-base font-semibold text-slate-900">{t.workspace.summaryCardTitle}</h2>
            {isEditor && !editingMeta && (
              <button
                type="button"
                onClick={startEditMeta}
                className="inline-flex items-center gap-1 rounded-lg border border-slate-200 px-2.5 py-1 text-xs font-medium text-slate-700 hover:bg-slate-50 cursor-pointer"
              >
                <Edit3 className="h-3.5 w-3.5" />
                <span>{t.workspace.editCaseBtn}</span>
              </button>
            )}
          </div>

          {editingMeta ? (
            <form onSubmit={handleSaveMeta} className="space-y-3">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <input
                  type="text"
                  required
                  value={metaName}
                  onChange={(e) => setMetaName(e.target.value)}
                  placeholder={t.intake.employeeName}
                  className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                />
                <input
                  type="text"
                  value={metaCode}
                  onChange={(e) => setMetaCode(e.target.value)}
                  placeholder={t.intake.employeeCode}
                  className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                />
                <input
                  type="text"
                  value={metaDept}
                  onChange={(e) => setMetaDept(e.target.value)}
                  placeholder={t.intake.department}
                  className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                />
                <input
                  type="number"
                  step="0.1"
                  min="0"
                  value={metaTenure}
                  onChange={(e) => setMetaTenure(e.target.value)}
                  className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                />
                <select
                  value={metaCategory}
                  onChange={(e) => setMetaCategory(e.target.value as CaseCategory)}
                  className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                >
                  {CASE_CATEGORIES.map((cat) => (
                    <option key={cat} value={cat}>
                      {t.categories[cat]}
                    </option>
                  ))}
                </select>
                <input
                  type="date"
                  value={metaDeadline}
                  onChange={(e) => setMetaDeadline(e.target.value)}
                  className="rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
                />
              </div>
              <textarea
                rows={3}
                value={metaSummary}
                onChange={(e) => setMetaSummary(e.target.value)}
                className="w-full rounded-lg border border-slate-300 px-3 py-1.5 text-sm"
              />
              <div className="flex justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setEditingMeta(false)}
                  className="rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-medium text-slate-700 cursor-pointer"
                >
                  {t.workspace.cancelBtn}
                </button>
                <button
                  type="submit"
                  className="rounded-lg bg-slate-900 px-3 py-1.5 text-xs font-medium text-white cursor-pointer"
                >
                  {t.workspace.saveCaseBtn}
                </button>
              </div>
            </form>
          ) : (
            <div className="space-y-4">
              <dl className="grid grid-cols-2 gap-4 sm:grid-cols-4 text-sm">
                <div>
                  <dt className="text-xs text-slate-500">{t.intake.category}</dt>
                  <dd className="mt-0.5 font-medium text-slate-900">
                    {t.categories[caseDetail.category]}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-slate-500">{t.intake.tenureYears}</dt>
                  <dd className="mt-0.5 font-medium text-slate-900">{caseDetail.tenureYears}</dd>
                </div>
                <div>
                  <dt className="text-xs text-slate-500">{t.intake.keyDeadline}</dt>
                  <dd className="mt-0.5 font-medium text-slate-900">
                    {caseDetail.keyDeadline ?? '—'}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-slate-500">{t.workspace.estimatedSeverance}</dt>
                  <dd className="mt-0.5 font-medium text-slate-900">
                    {caseDetail.estimatedSeverance !== null
                      ? `¥${caseDetail.estimatedSeverance.toLocaleString()}`
                      : t.workspace.severanceNotSet}
                  </dd>
                </div>
              </dl>

              <div className="rounded-xl bg-slate-50 p-4 text-sm text-slate-700 whitespace-pre-wrap border border-slate-100">
                {caseDetail.summary || '—'}
              </div>
            </div>
          )}
        </section>

        {/* Slot for Ticket #4: Embedded Severance Calculator Card */}
        <section
          data-testid="severance-calculator-slot"
          className="rounded-2xl border border-dashed border-slate-300 bg-slate-50/70 p-6 flex flex-col justify-between"
        >
          <div>
            <div className="flex items-center gap-2 text-slate-800">
              <Calculator className="h-4 w-4 text-slate-500" />
              <h2 className="text-sm font-semibold">{t.workspace.severancePlaceholderTitle}</h2>
            </div>
            <p className="mt-2 text-xs text-slate-500 leading-relaxed">
              {t.workspace.severancePlaceholderDesc}
            </p>
          </div>
          <div className="mt-4 pt-4 border-t border-slate-200/80 text-xs text-slate-500 flex items-center justify-between">
            <span>{t.workspace.estimatedSeverance}</span>
            <span className="font-semibold text-slate-800">
              {caseDetail.estimatedSeverance !== null
                ? `¥${caseDetail.estimatedSeverance.toLocaleString()}`
                : t.workspace.severanceNotSet}
            </span>
          </div>
        </section>
      </div>

      {/* Row 3: Chronological Timeline */}
      <section className="rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-4">
        <div className="flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Clock className="h-4 w-4 text-slate-500" />
            <h2 className="text-base font-semibold text-slate-900">{t.workspace.timelineTitle}</h2>
          </div>
          {isEditor && (
            <button
              type="button"
              onClick={openAddTimeline}
              className="inline-flex items-center gap-1.5 rounded-lg bg-slate-900 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-800 cursor-pointer"
            >
              <Plus className="h-3.5 w-3.5" />
              <span>{t.workspace.addEventBtn}</span>
            </button>
          )}
        </div>

        {showTimelineForm && isEditor && (
          <form
            onSubmit={handleSaveTimeline}
            className="rounded-xl border border-slate-200 bg-slate-50 p-4 space-y-3"
          >
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
              <div>
                <label htmlFor="tl-date" className="block text-xs font-medium text-slate-700">
                  {t.workspace.eventDate}
                </label>
                <input
                  id="tl-date"
                  type="date"
                  required
                  value={evDate}
                  onChange={(e) => setEvDate(e.target.value)}
                  className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
                />
              </div>

              <div className="sm:col-span-2">
                <label htmlFor="tl-evidence" className="block text-xs font-medium text-slate-700">
                  {t.workspace.linkedEvidence}
                </label>
                <select
                  id="tl-evidence"
                  value={evLinkedId}
                  onChange={(e) => setEvLinkedId(e.target.value)}
                  className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
                >
                  <option value="">{t.workspace.noLinkedEvidence}</option>
                  {caseDetail.evidenceFiles.map((ev) => (
                    <option key={ev.id} value={ev.id}>
                      {ev.originalFileName}
                    </option>
                  ))}
                </select>
              </div>
            </div>

            <div>
              <label htmlFor="tl-desc" className="block text-xs font-medium text-slate-700">
                {t.workspace.eventDescription}
              </label>
              <textarea
                id="tl-desc"
                required
                rows={2}
                value={evDesc}
                onChange={(e) => setEvDesc(e.target.value)}
                placeholder={t.workspace.eventDescriptionPlaceholder}
                className="mt-1 block w-full rounded-lg border border-slate-300 bg-white px-2.5 py-1.5 text-sm"
              />
            </div>

            <div className="flex flex-wrap items-center justify-between gap-2">
              <label className="inline-flex items-center gap-2 text-xs text-slate-700 cursor-pointer">
                <input
                  type="checkbox"
                  checked={evUrgent}
                  onChange={(e) => setEvUrgent(e.target.checked)}
                  className="rounded border-slate-300"
                />
                <span>{t.workspace.urgentFlag}</span>
              </label>

              <div className="flex items-center gap-2">
                <button
                  type="button"
                  onClick={() => setShowTimelineForm(false)}
                  className="rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 cursor-pointer"
                >
                  {t.workspace.cancelBtn}
                </button>
                <button
                  type="submit"
                  className="rounded-lg bg-slate-900 px-3 py-1.5 text-xs font-medium text-white cursor-pointer"
                >
                  {t.workspace.saveEventBtn}
                </button>
              </div>
            </div>
          </form>
        )}

        {caseDetail.timelineEvents.length === 0 ? (
          <p className="text-sm text-slate-400 py-4 text-center">{t.workspace.timelineEmpty}</p>
        ) : (
          <ol className="relative border-l border-slate-200 ml-2 space-y-4">
            {caseDetail.timelineEvents.map((ev) => (
              <li key={ev.id} className="pl-5 relative">
                <span
                  className={`absolute -left-[5px] top-1.5 h-2.5 w-2.5 rounded-full ring-4 ring-white ${
                    ev.isUrgent ? 'bg-red-500' : 'bg-slate-400'
                  }`}
                />
                <div className="flex flex-wrap items-start justify-between gap-2 rounded-xl border border-slate-100 bg-slate-50/70 p-3.5">
                  <div className="space-y-1 min-w-0">
                    <div className="flex flex-wrap items-center gap-2 text-xs">
                      <span className="inline-flex items-center gap-1 font-mono font-medium text-slate-600">
                        <Calendar className="h-3 w-3" />
                        {ev.eventDate}
                      </span>
                      {ev.isUrgent && (
                        <span className="rounded-full bg-red-100 px-2 py-0.5 text-[11px] font-medium text-red-700">
                          {t.workspace.urgentFlag}
                        </span>
                      )}
                      {ev.linkedEvidenceFileName && (
                        <span className="inline-flex items-center gap-1 rounded-full bg-blue-50 px-2 py-0.5 text-[11px] font-medium text-blue-700">
                          <Link2 className="h-3 w-3" />
                          {ev.linkedEvidenceFileName}
                        </span>
                      )}
                    </div>
                    <p className="text-sm text-slate-800">{ev.description}</p>
                  </div>

                  {isEditor && (
                    <div className="flex items-center gap-1 shrink-0">
                      <button
                        type="button"
                        onClick={() => openEditTimeline(ev)}
                        className="rounded-md p-1.5 text-slate-400 hover:bg-white hover:text-slate-700 cursor-pointer"
                        aria-label={t.workspace.editBtn}
                      >
                        <Edit3 className="h-3.5 w-3.5" />
                      </button>
                      <button
                        type="button"
                        onClick={() => void handleDeleteTimeline(ev.id)}
                        className="rounded-md p-1.5 text-slate-400 hover:bg-red-50 hover:text-red-600 cursor-pointer"
                        aria-label={t.workspace.deleteBtn}
                      >
                        <Trash2 className="h-3.5 w-3.5" />
                      </button>
                    </div>
                  )}
                </div>
              </li>
            ))}
          </ol>
        )}
      </section>

      {/* Row 4: Immutable Evidence Archive */}
      <section
        onDragOver={(e) => e.preventDefault()}
        onDrop={handleEvidenceDrop}
        className="rounded-2xl border border-slate-200 bg-white p-6 shadow-xs space-y-4"
      >
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div>
            <div className="flex items-center gap-2">
              <ShieldCheck className="h-4 w-4 text-emerald-600" />
              <h2 className="text-base font-semibold text-slate-900">{t.workspace.evidenceTitle}</h2>
            </div>
            <p className="mt-1 text-xs text-slate-500">{t.workspace.evidenceImmutableNote}</p>
          </div>

          {isEditor && (
            <div className="flex flex-wrap items-center gap-2">
              <button
                type="button"
                disabled={uploading}
                onClick={() => generalUploadRef.current?.click()}
                className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-800 hover:bg-slate-50 cursor-pointer"
              >
                <Upload className="h-3.5 w-3.5" />
                <span>{uploading ? t.workspace.uploading : t.workspace.uploadGeneralBtn}</span>
              </button>
              <button
                type="button"
                disabled={uploading}
                onClick={() => chatUploadRef.current?.click()}
                className="inline-flex items-center gap-1.5 rounded-lg bg-emerald-700 px-3 py-1.5 text-xs font-medium text-white hover:bg-emerald-800 cursor-pointer"
              >
                <ImageIcon className="h-3.5 w-3.5" />
                <span>{uploading ? t.workspace.uploading : t.workspace.uploadChatBtn}</span>
              </button>

              <input
                ref={generalUploadRef}
                data-testid="workspace-upload-input"
                type="file"
                multiple
                accept=".pdf,.docx,.png,.jpg,.jpeg"
                className="hidden"
                onChange={(e) => {
                  const files = Array.from(e.target.files ?? []);
                  void handleUploadFiles(files, false);
                  e.target.value = '';
                }}
              />
              <input
                ref={chatUploadRef}
                data-testid="workspace-chat-upload-input"
                type="file"
                multiple
                accept=".png,.jpg,.jpeg"
                className="hidden"
                onChange={(e) => {
                  const files = Array.from(e.target.files ?? []);
                  void handleUploadFiles(files, true);
                  e.target.value = '';
                }}
              />
            </div>
          )}
        </div>

        {caseDetail.evidenceFiles.length === 0 ? (
          <p className="py-6 text-center text-sm text-slate-400">{t.workspace.evidenceEmpty}</p>
        ) : (
          <div className="divide-y divide-slate-100 rounded-xl border border-slate-200 overflow-hidden">
            {caseDetail.evidenceFiles.map((ev) => (
              <div
                key={ev.id}
                data-testid={`evidence-row-${ev.id}`}
                className="flex flex-wrap items-center justify-between gap-3 bg-white px-4 py-3 hover:bg-slate-50/70"
              >
                <div className="min-w-0 flex-1 space-y-1">
                  <div className="flex flex-wrap items-center gap-2">
                    {ev.isChatScreenshot ? (
                      <ImageIcon className="h-4 w-4 shrink-0 text-emerald-600" />
                    ) : (
                      <FileText className="h-4 w-4 shrink-0 text-slate-400" />
                    )}
                    <span className="truncate text-sm font-medium text-slate-900">
                      {ev.originalFileName}
                    </span>
                    {ev.isChatScreenshot && (
                      <span className="rounded-full bg-emerald-50 px-2 py-0.5 text-[11px] font-medium text-emerald-700 ring-1 ring-emerald-600/20">
                        {t.workspace.chatBadge}
                      </span>
                    )}
                    {ev.isChatScreenshot && (
                      <span className="rounded-full bg-slate-100 px-2 py-0.5 text-[11px] font-medium text-slate-600">
                        {t.ocrStatus[ev.ocrStatus]}
                      </span>
                    )}
                  </div>

                  <div className="flex flex-wrap items-center gap-3 text-xs text-slate-500">
                    <span>{formatFileSize(ev.fileSize)}</span>
                    <button
                      type="button"
                      onClick={() => void handleCopySha(ev)}
                      title={ev.sha256Hash}
                      className="inline-flex items-center gap-1 font-mono text-[11px] text-slate-500 hover:text-slate-900 cursor-pointer"
                    >
                      <span>SHA-256: {ev.sha256Hash.slice(0, 12)}…</span>
                      {copiedHashId === ev.id ? (
                        <Check className="h-3 w-3 text-emerald-600" />
                      ) : (
                        <Copy className="h-3 w-3" />
                      )}
                    </button>
                  </div>
                </div>

                <div className="flex items-center gap-2 shrink-0">
                  <button
                    type="button"
                    onClick={() => setPreviewFile(ev)}
                    className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100 cursor-pointer"
                  >
                    <Eye className="h-3.5 w-3.5" />
                    <span>{t.workspace.previewBtn}</span>
                  </button>

                  <a
                    href={evidenceDownloadUrl(caseDetail.id, ev.id)}
                    download={ev.originalFileName}
                    className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100"
                  >
                    <Download className="h-3.5 w-3.5" />
                    <span>{t.workspace.downloadBtn}</span>
                  </a>

                  {isEditor && (
                    <button
                      type="button"
                      onClick={() => void handleArchiveEvidence(ev.id)}
                      className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-2.5 py-1.5 text-xs font-medium text-slate-600 hover:border-red-200 hover:bg-red-50 hover:text-red-700 cursor-pointer"
                    >
                      <Archive className="h-3.5 w-3.5" />
                      <span>{t.workspace.archiveBtn}</span>
                    </button>
                  )}
                </div>
              </div>
            ))}
          </div>
        )}
      </section>

      {previewFile && (
        <EvidencePreviewModal
          caseId={caseDetail.id}
          evidence={previewFile}
          onClose={() => setPreviewFile(null)}
        />
      )}
    </div>
  );
}
