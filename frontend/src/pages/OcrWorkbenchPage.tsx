import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import {
  ArrowDown,
  ArrowLeft,
  ArrowUp,
  FileDown,
  FileText,
  Lock,
  Pencil,
  Plus,
  RefreshCw,
  RotateCcw,
  Search,
  Trash2,
  Upload,
} from 'lucide-react';
import { evidenceContentUrl, uploadEvidence, type EvidenceFile, type OcrStatus } from '../api/cases';
import { exportOcrDocxUrl, exportOcrPdfUrl } from '../api/exports';
import {
  createOcrMessage,
  deleteOcrMessage,
  getOcrWorkbench,
  parseBbox,
  reorderOcrScreenshots,
  rerunScreenshotOcr,
  SPEAKER_ROLES,
  updateOcrMessage,
  type ChatOcrMessage,
  type OcrWorkbenchData,
  type SpeakerRole,
} from '../api/ocr';
import { useAuth } from '../auth/AuthContext';
import { useI18n } from '../i18n/I18nContext';

function escapeRegExp(input: string): string {
  return input.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

function countKeywordMatches(text: string, query: string): number {
  const trimmed = query.trim();
  if (!trimmed) return 0;
  const regex = new RegExp(escapeRegExp(trimmed), 'gi');
  return (text.match(regex) ?? []).length;
}

function renderHighlightedText(text: string, query: string) {
  const trimmed = query.trim();
  if (!trimmed) return text;

  const regex = new RegExp(`(${escapeRegExp(trimmed)})`, 'gi');
  const parts = text.split(regex);
  return parts.map((part, idx) =>
    part.toLowerCase() === trimmed.toLowerCase() ? (
      <mark key={idx} className="rounded bg-amber-200 px-0.5 text-slate-900">
        {part}
      </mark>
    ) : (
      <span key={idx}>{part}</span>
    ),
  );
}

function ocrStatusBadgeClass(status: OcrStatus): string {
  switch (status) {
    case 'Completed':
      return 'bg-emerald-50 text-emerald-700 border-emerald-200';
    case 'Processing':
      return 'bg-sky-50 text-sky-700 border-sky-200';
    case 'Pending':
      return 'bg-amber-50 text-amber-700 border-amber-200';
    case 'Failed':
      return 'bg-rose-50 text-rose-700 border-rose-200';
    default:
      return 'bg-slate-100 text-slate-600 border-slate-200';
  }
}

function speakerBadgeClass(role: SpeakerRole): string {
  switch (role) {
    case 'HR':
      return 'bg-emerald-100 text-emerald-800 border-emerald-200';
    case 'Employee':
      return 'bg-blue-100 text-blue-800 border-blue-200';
    case 'Timestamp':
      return 'bg-slate-100 text-slate-600 border-slate-200';
    case 'System':
      return 'bg-amber-100 text-amber-800 border-amber-200';
  }
}

export function OcrWorkbenchPage() {
  const { id } = useParams();
  const caseId = Number(id);
  const { isEditor } = useAuth();
  const { lang, t } = useI18n();

  const [data, setData] = useState<OcrWorkbenchData | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  const [activeShotId, setActiveShotId] = useState<number | null>(null);
  const [activeMessageId, setActiveMessageId] = useState<number | null>(null);

  const [searchQuery, setSearchQuery] = useState('');
  const [uploading, setUploading] = useState(false);
  const [draggedShotId, setDraggedShotId] = useState<number | null>(null);

  // Inline edit state
  const [editingMessageId, setEditingMessageId] = useState<number | null>(null);
  const [editText, setEditText] = useState('');
  const [editRole, setEditRole] = useState<SpeakerRole>('Employee');
  const [editTimeText, setEditTimeText] = useState('');

  // Manual add state
  const [showAddForm, setShowAddForm] = useState(false);
  const [addText, setAddText] = useState('');
  const [addRole, setAddRole] = useState<SpeakerRole>('Employee');

  // Force-overwrite confirmation modal
  const [forceConfirmShot, setForceConfirmShot] = useState<EvidenceFile | null>(null);

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const bboxRefs = useRef<Record<number, HTMLButtonElement | null>>({});

  const loadWorkbench = useCallback(
    async (silent = false) => {
      if (!Number.isFinite(caseId)) return;
      if (!silent) setLoading(true);
      try {
        const res = await getOcrWorkbench(caseId);
        setData(res);
        setError(null);
        setActiveShotId((prev) => {
          if (prev && res.screenshots.some((s) => s.id === prev)) return prev;
          return res.screenshots[0]?.id ?? null;
        });
      } catch (err) {
        setError(err instanceof Error ? err.message : t.ocr.notFound);
      } finally {
        if (!silent) setLoading(false);
      }
    },
    [caseId, t.ocr.notFound],
  );

  useEffect(() => {
    void loadWorkbench(false);
  }, [loadWorkbench]);

  // Auto-poll while any screenshot is Pending or Processing
  const hasInFlightOcr = useMemo(
    () => Boolean(data?.screenshots.some((s) => s.ocrStatus === 'Pending' || s.ocrStatus === 'Processing')),
    [data],
  );

  useEffect(() => {
    if (!hasInFlightOcr) return;
    const timer = window.setInterval(() => {
      void loadWorkbench(true);
    }, 2000);
    return () => window.clearInterval(timer);
  }, [hasInFlightOcr, loadWorkbench]);

  // Smoothly focus active bounding box when activeMessageId changes
  useEffect(() => {
    if (activeMessageId === null) return;
    const el = bboxRefs.current[activeMessageId];
    if (el && typeof el.scrollIntoView === 'function') {
      el.scrollIntoView({ behavior: 'smooth', block: 'center', inline: 'center' });
    }
  }, [activeMessageId, activeShotId]);

  const activeShot = useMemo(
    () => data?.screenshots.find((s) => s.id === activeShotId) ?? data?.screenshots[0] ?? null,
    [data, activeShotId],
  );

  const activeShotMessages = useMemo(
    () => (activeShot ? (data?.messages ?? []).filter((m) => m.evidenceFileId === activeShot.id) : []),
    [data, activeShot],
  );

  const screenshotNameById = useMemo(() => {
    const map = new Map<number, string>();
    for (const s of data?.screenshots ?? []) {
      map.set(s.id, s.originalFileName);
    }
    return map;
  }, [data]);

  const totalSearchHits = useMemo(() => {
    if (!searchQuery.trim() || !data) return 0;
    return data.messages.reduce((sum, m) => sum + countKeywordMatches(m.textContent, searchQuery), 0);
  }, [data, searchQuery]);

  const handleUploadFiles = async (files: FileList | File[] | null) => {
    if (!files || !isEditor) return;
    const list = Array.from(files).filter((f) => /\.(png|jpe?g)$/i.test(f.name));
    if (list.length === 0) return;

    setUploading(true);
    try {
      await uploadEvidence(caseId, list, true);
      await loadWorkbench(true);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Upload failed');
    } finally {
      setUploading(false);
    }
  };

  const applyReorder = async (newIds: number[]) => {
    if (!data || !isEditor) return;
    try {
      await reorderOcrScreenshots(caseId, newIds);
      await loadWorkbench(true);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Reorder failed');
    }
  };

  const handleMoveShot = async (index: number, delta: -1 | 1) => {
    if (!data) return;
    const target = index + delta;
    if (target < 0 || target >= data.screenshots.length) return;
    const ids = data.screenshots.map((s) => s.id);
    const [moved] = ids.splice(index, 1);
    ids.splice(target, 0, moved);
    await applyReorder(ids);
  };

  const handleDropOnShot = async (targetShotId: number) => {
    if (!data || draggedShotId === null || draggedShotId === targetShotId) {
      setDraggedShotId(null);
      return;
    }
    const ids = data.screenshots.map((s) => s.id);
    const fromIdx = ids.indexOf(draggedShotId);
    const toIdx = ids.indexOf(targetShotId);
    if (fromIdx === -1 || toIdx === -1) {
      setDraggedShotId(null);
      return;
    }
    const [moved] = ids.splice(fromIdx, 1);
    ids.splice(toIdx, 0, moved);
    setDraggedShotId(null);
    await applyReorder(ids);
  };

  const handleRerun = async (evidenceId: number, forceOverwrite: boolean) => {
    if (!isEditor) return;
    try {
      await rerunScreenshotOcr(caseId, evidenceId, forceOverwrite);
      setForceConfirmShot(null);
      await loadWorkbench(true);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Re-run failed');
    }
  };

  const startEdit = (msg: ChatOcrMessage) => {
    setEditingMessageId(msg.id);
    setEditText(msg.textContent);
    setEditRole(msg.speakerRole);
    setEditTimeText(msg.messageTimeText ?? '');
  };

  const handleSaveEdit = async (messageId: number) => {
    if (!editText.trim()) return;
    try {
      const updated = await updateOcrMessage(caseId, messageId, {
        textContent: editText.trim(),
        speakerRole: editRole,
        messageTimeText: editTimeText.trim() || null,
      });
      setData((prev) =>
        prev
          ? { ...prev, messages: prev.messages.map((m) => (m.id === messageId ? updated : m)) }
          : prev,
      );
      setEditingMessageId(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Update failed');
    }
  };

  const handleDeleteMessage = async (messageId: number) => {
    try {
      await deleteOcrMessage(caseId, messageId);
      setData((prev) =>
        prev ? { ...prev, messages: prev.messages.filter((m) => m.id !== messageId) } : prev,
      );
      if (activeMessageId === messageId) setActiveMessageId(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Delete failed');
    }
  };

  const handleAddMessage = async () => {
    if (!activeShot || !addText.trim()) return;
    try {
      const created = await createOcrMessage(caseId, {
        evidenceFileId: activeShot.id,
        speakerRole: addRole,
        textContent: addText.trim(),
      });
      setData((prev) => (prev ? { ...prev, messages: [...prev.messages, created] } : prev));
      setAddText('');
      setShowAddForm(false);
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Add failed');
    }
  };

  const handleCardClick = (msg: ChatOcrMessage) => {
    setActiveShotId(msg.evidenceFileId);
    setActiveMessageId(msg.id);
  };

  if (loading) {
    return (
      <div className="rounded-2xl border border-slate-200 bg-white p-8 text-sm text-slate-500">
        {t.ocr.loading}
      </div>
    );
  }

  if (!data) {
    return (
      <div className="rounded-2xl border border-slate-200 bg-white p-8">
        <p className="text-sm text-rose-600">{error ?? t.ocr.notFound}</p>
        <Link to="/" className="mt-4 inline-flex items-center gap-1.5 text-sm text-indigo-600 hover:underline">
          <ArrowLeft className="h-4 w-4" />
          {t.workspace.backToDashboard}
        </Link>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-4">
      {/* Top Workbench Header */}
      <div className="flex flex-wrap items-center justify-between gap-3 rounded-2xl border border-slate-200 bg-white px-5 py-4 shadow-xs">
        <div className="flex flex-wrap items-center gap-3">
          <Link
            to={`/cases/${data.caseId}`}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50"
          >
            <ArrowLeft className="h-3.5 w-3.5" />
            {t.ocr.backToCase}
          </Link>
          <div>
            <h1 className="text-lg font-semibold text-slate-900">
              {t.ocr.title} · <span className="font-mono text-indigo-700">{data.caseNo}</span>
            </h1>
            <p className="text-xs text-slate-500">{data.employeeName}</p>
          </div>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {hasInFlightOcr && (
            <span className="inline-flex items-center gap-1.5 rounded-full border border-sky-200 bg-sky-50 px-3 py-1 text-xs font-medium text-sky-700">
              <RefreshCw className="h-3.5 w-3.5 animate-spin" />
              {t.ocr.pollingBadge}
            </span>
          )}
          <a
            href={exportOcrPdfUrl(data.caseId, lang)}
            download={`${data.caseNo}_ChatOcrEvidence.pdf`}
            data-testid="ocr-export-pdf-btn"
            className="inline-flex items-center gap-1.5 rounded-lg bg-slate-900 px-3 py-1.5 text-xs font-medium text-white hover:bg-slate-800 transition-colors"
          >
            <FileDown className="h-3.5 w-3.5" />
            <span>{t.ocr.exportPdfBtn}</span>
          </a>
          <a
            href={exportOcrDocxUrl(data.caseId, lang)}
            download={`${data.caseNo}_ChatTranscript.docx`}
            data-testid="ocr-export-docx-btn"
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-300 bg-white px-3 py-1.5 text-xs font-medium text-slate-800 hover:bg-slate-50 transition-colors"
          >
            <FileText className="h-3.5 w-3.5 text-indigo-600" />
            <span>{t.ocr.exportDocxBtn}</span>
          </a>
          <button
            type="button"
            onClick={() => void loadWorkbench(true)}
            className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50"
          >
            <RefreshCw className="h-3.5 w-3.5" />
          </button>
        </div>
      </div>

      {!isEditor && (
        <div className="rounded-xl border border-slate-200 bg-slate-50 px-4 py-2.5 text-xs text-slate-600">
          {t.ocr.viewerBanner}
        </div>
      )}

      {error && (
        <div className="rounded-xl border border-rose-200 bg-rose-50 px-4 py-2.5 text-xs text-rose-700">
          {error}
        </div>
      )}

      {/* Three-Pane Workbench Grid */}
      <div className="grid grid-cols-1 gap-4 lg:grid-cols-12">
        {/* LEFT PANE: Screenshot Queue */}
        <section
          aria-label={t.ocr.queueTitle}
          className="flex flex-col gap-3 rounded-2xl border border-slate-200 bg-white p-4 shadow-xs lg:col-span-3"
        >
          <div>
            <h2 className="text-sm font-semibold text-slate-900">
              {t.ocr.queueTitle} ({data.screenshots.length})
            </h2>
            <p className="mt-0.5 text-xs text-slate-500">{t.ocr.queueHint}</p>
          </div>

          {isEditor && (
            <div
              data-testid="ocr-upload-dropzone"
              onDragOver={(e) => e.preventDefault()}
              onDrop={(e) => {
                e.preventDefault();
                void handleUploadFiles(e.dataTransfer.files);
              }}
              onClick={() => fileInputRef.current?.click()}
              className="cursor-pointer rounded-xl border-2 border-dashed border-slate-300 bg-slate-50 p-3 text-center transition hover:border-indigo-400 hover:bg-indigo-50/40"
            >
              <Upload className="mx-auto h-5 w-5 text-slate-400" />
              <p className="mt-1 text-xs font-medium text-slate-700">
                {uploading ? t.ocr.uploading : t.ocr.dropzoneTitle}
              </p>
              <p className="mt-0.5 text-[11px] text-slate-500">{t.ocr.dropzoneHint}</p>
              <input
                ref={fileInputRef}
                type="file"
                accept=".png,.jpg,.jpeg,image/png,image/jpeg"
                multiple
                className="hidden"
                onChange={(e) => {
                  void handleUploadFiles(e.target.files);
                  e.target.value = '';
                }}
              />
            </div>
          )}

          <div className="flex flex-col gap-2">
            {data.screenshots.length === 0 ? (
              <p className="rounded-xl bg-slate-50 p-4 text-center text-xs text-slate-500">
                {t.ocr.noScreenshots}
              </p>
            ) : (
              data.screenshots.map((shot, idx) => {
                const isSelected = activeShot?.id === shot.id;
                return (
                  <div
                    key={shot.id}
                    data-testid={`ocr-shot-item-${shot.id}`}
                    draggable={isEditor}
                    onDragStart={() => setDraggedShotId(shot.id)}
                    onDragOver={(e) => e.preventDefault()}
                    onDrop={() => void handleDropOnShot(shot.id)}
                    onClick={() => setActiveShotId(shot.id)}
                    className={`cursor-pointer rounded-xl border p-2.5 transition ${
                      isSelected
                        ? 'border-indigo-500 bg-indigo-50/50 ring-1 ring-indigo-500'
                        : 'border-slate-200 bg-white hover:border-slate-300'
                    }`}
                  >
                    <div className="flex items-start justify-between gap-2">
                      <div className="min-w-0">
                        <div className="flex items-center gap-1.5">
                          <span className="inline-flex h-5 w-5 shrink-0 items-center justify-center rounded-full bg-slate-100 text-[11px] font-semibold text-slate-700">
                            {idx + 1}
                          </span>
                          <span className="truncate text-xs font-medium text-slate-900">
                            {shot.originalFileName}
                          </span>
                        </div>
                        <div className="mt-1.5 flex flex-wrap items-center gap-1.5">
                          <span
                            className={`inline-flex items-center rounded-full border px-2 py-0.5 text-[11px] font-medium ${ocrStatusBadgeClass(shot.ocrStatus)}`}
                          >
                            {t.ocrStatus[shot.ocrStatus]}
                          </span>
                        </div>
                        {shot.ocrError && (
                          <p className="mt-1 text-[11px] text-rose-600">{shot.ocrError}</p>
                        )}
                      </div>

                      {isEditor && (
                        <div className="flex shrink-0 flex-col gap-1" onClick={(e) => e.stopPropagation()}>
                          <button
                            type="button"
                            title={t.ocr.moveUp}
                            disabled={idx === 0}
                            onClick={() => void handleMoveShot(idx, -1)}
                            className="rounded border border-slate-200 p-1 text-slate-500 hover:bg-slate-100 disabled:opacity-30"
                          >
                            <ArrowUp className="h-3 w-3" />
                          </button>
                          <button
                            type="button"
                            title={t.ocr.moveDown}
                            disabled={idx === data.screenshots.length - 1}
                            onClick={() => void handleMoveShot(idx, 1)}
                            className="rounded border border-slate-200 p-1 text-slate-500 hover:bg-slate-100 disabled:opacity-30"
                          >
                            <ArrowDown className="h-3 w-3" />
                          </button>
                        </div>
                      )}
                    </div>

                    {isEditor && (
                      <div
                        className="mt-2 flex flex-wrap items-center gap-1.5 border-t border-slate-100 pt-2"
                        onClick={(e) => e.stopPropagation()}
                      >
                        <button
                          type="button"
                          data-testid={`ocr-rerun-btn-${shot.id}`}
                          title={t.ocr.rerunTooltip}
                          onClick={() => void handleRerun(shot.id, false)}
                          className="inline-flex items-center gap-1 rounded-md border border-slate-200 bg-white px-2 py-1 text-[11px] font-medium text-slate-700 hover:bg-slate-50"
                        >
                          <RotateCcw className="h-3 w-3" />
                          {t.ocr.rerunBtn}
                        </button>
                        <button
                          type="button"
                          data-testid={`ocr-force-rerun-btn-${shot.id}`}
                          onClick={() => setForceConfirmShot(shot)}
                          className="inline-flex items-center gap-1 rounded-md border border-rose-200 bg-rose-50 px-2 py-1 text-[11px] font-medium text-rose-700 hover:bg-rose-100"
                        >
                          {t.ocr.forceRerunBtn}
                        </button>
                      </div>
                    )}
                  </div>
                );
              })
            )}
          </div>
        </section>

        {/* CENTER PANE: High-Res Original Preview + Normalized Bbox Overlays */}
        <section
          aria-label={t.ocr.previewTitle}
          className="flex flex-col gap-3 rounded-2xl border border-slate-200 bg-white p-4 shadow-xs lg:col-span-4"
        >
          <div>
            <h2 className="text-sm font-semibold text-slate-900">{t.ocr.previewTitle}</h2>
            <p className="mt-0.5 text-xs text-slate-500">{t.ocr.previewHint}</p>
          </div>

          {!activeShot ? (
            <div className="flex min-h-[360px] items-center justify-center rounded-xl bg-slate-50 p-6 text-xs text-slate-500">
              {t.ocr.noActiveShot}
            </div>
          ) : (
            <div className="max-h-[72vh] overflow-auto rounded-xl border border-slate-200 bg-slate-100 p-2">
              <div className="relative inline-block w-full">
                <img
                  data-testid="ocr-preview-image"
                  src={evidenceContentUrl(caseId, activeShot.id)}
                  alt={activeShot.originalFileName}
                  className="block h-auto w-full rounded-lg select-none"
                />
                {activeShotMessages.map((msg) => {
                  const bbox = parseBbox(msg.bboxJson);
                  if (!bbox) return null;
                  const isActive = activeMessageId === msg.id;
                  return (
                    <button
                      key={msg.id}
                      ref={(el) => {
                        bboxRefs.current[msg.id] = el;
                      }}
                      type="button"
                      data-testid={`ocr-bbox-${msg.id}`}
                      data-active={isActive ? 'true' : 'false'}
                      onClick={() => setActiveMessageId(msg.id)}
                      title={msg.textContent}
                      style={{
                        left: `${bbox.x * 100}%`,
                        top: `${bbox.y * 100}%`,
                        width: `${bbox.w * 100}%`,
                        height: `${bbox.h * 100}%`,
                      }}
                      className={`absolute rounded transition-all ${
                        isActive
                          ? 'z-20 border-2 border-red-600 bg-red-500/25 shadow-[0_0_0_2px_rgba(220,38,38,0.35)]'
                          : 'z-10 border border-indigo-400/70 bg-indigo-400/15 hover:bg-indigo-400/25'
                      }`}
                    />
                  );
                })}
              </div>
            </div>
          )}
        </section>

        {/* RIGHT PANE: Continuous Structured Dialogue Stream + Cross-Screenshot Search */}
        <section
          aria-label={t.ocr.dialogueTitle}
          className="flex flex-col gap-3 rounded-2xl border border-slate-200 bg-white p-4 shadow-xs lg:col-span-5"
        >
          <div className="flex flex-wrap items-center justify-between gap-2">
            <h2 className="text-sm font-semibold text-slate-900">
              {t.ocr.dialogueTitle} ({data.messages.length})
            </h2>
            {isEditor && activeShot && (
              <button
                type="button"
                data-testid="ocr-add-message-toggle"
                onClick={() => setShowAddForm((v) => !v)}
                className="inline-flex items-center gap-1 rounded-lg bg-indigo-600 px-2.5 py-1.5 text-xs font-medium text-white hover:bg-indigo-700"
              >
                <Plus className="h-3.5 w-3.5" />
                {t.ocr.addMessageBtn}
              </button>
            )}
          </div>

          {/* Keyword Search Bar */}
          <div className="flex items-center gap-2">
            <div className="relative flex-1">
              <Search className="pointer-events-none absolute top-1/2 left-3 h-4 w-4 -translate-y-1/2 text-slate-400" />
              <input
                type="text"
                data-testid="ocr-search-input"
                value={searchQuery}
                onChange={(e) => setSearchQuery(e.target.value)}
                placeholder={t.ocr.searchPlaceholder}
                className="w-full rounded-xl border border-slate-200 py-2 pr-3 pl-9 text-xs text-slate-900 focus:border-indigo-500 focus:outline-none"
              />
            </div>
            {searchQuery.trim() && (
              <span
                data-testid="ocr-search-hits"
                className="shrink-0 rounded-full border border-amber-200 bg-amber-50 px-2.5 py-1 text-xs font-semibold text-amber-800"
              >
                {totalSearchHits} {t.ocr.searchHitsSuffix}
              </span>
            )}
          </div>

          {/* Manual Add Form (Editor only) */}
          {isEditor && showAddForm && activeShot && (
            <div className="rounded-xl border border-indigo-200 bg-indigo-50/40 p-3">
              <div className="mb-2 flex items-center gap-2">
                <span className="text-[11px] font-medium text-slate-600">
                  {activeShot.originalFileName}
                </span>
                <select
                  value={addRole}
                  onChange={(e) => setAddRole(e.target.value as SpeakerRole)}
                  className="rounded-lg border border-slate-200 bg-white px-2 py-1 text-xs"
                >
                  {SPEAKER_ROLES.map((r) => (
                    <option key={r} value={r}>
                      {t.ocr.speakerRoles[r]}
                    </option>
                  ))}
                </select>
              </div>
              <textarea
                data-testid="ocr-add-message-text"
                rows={2}
                value={addText}
                onChange={(e) => setAddText(e.target.value)}
                placeholder={t.ocr.addMessagePlaceholder}
                className="w-full rounded-lg border border-slate-200 bg-white p-2 text-xs text-slate-900 focus:border-indigo-500 focus:outline-none"
              />
              <div className="mt-2 flex justify-end gap-2">
                <button
                  type="button"
                  onClick={() => setShowAddForm(false)}
                  className="rounded-lg border border-slate-200 bg-white px-3 py-1 text-xs text-slate-600"
                >
                  {t.ocr.cancelBtn}
                </button>
                <button
                  type="button"
                  data-testid="ocr-add-message-submit"
                  onClick={() => void handleAddMessage()}
                  className="rounded-lg bg-indigo-600 px-3 py-1 text-xs font-medium text-white hover:bg-indigo-700"
                >
                  {t.ocr.addMessageSubmit}
                </button>
              </div>
            </div>
          )}

          {/* Dialogue Cards */}
          <div className="flex max-h-[66vh] flex-col gap-2 overflow-y-auto pr-1">
            {data.messages.length === 0 ? (
              <p className="rounded-xl bg-slate-50 p-6 text-center text-xs text-slate-500">
                {t.ocr.noMessages}
              </p>
            ) : (
              data.messages.map((msg, idx) => {
                const prevShotId = idx > 0 ? data.messages[idx - 1].evidenceFileId : null;
                const showShotDivider = prevShotId !== msg.evidenceFileId;
                const isSelected = activeMessageId === msg.id;
                const isEditing = editingMessageId === msg.id;

                return (
                  <div key={msg.id}>
                    {showShotDivider && (
                      <div className="my-2 flex items-center gap-2 text-[11px] font-medium text-slate-400">
                        <span className="h-px flex-1 bg-slate-200" />
                        <span>{screenshotNameById.get(msg.evidenceFileId) ?? `#${msg.evidenceFileId}`}</span>
                        <span className="h-px flex-1 bg-slate-200" />
                      </div>
                    )}

                    <div
                      data-testid={`ocr-message-card-${msg.id}`}
                      onClick={() => handleCardClick(msg)}
                      className={`cursor-pointer rounded-xl border p-3 transition ${
                        isSelected
                          ? 'border-red-400 bg-red-50/40 ring-1 ring-red-400'
                          : 'border-slate-200 bg-white hover:border-slate-300'
                      }`}
                    >
                      <div className="flex items-center justify-between gap-2">
                        <div className="flex flex-wrap items-center gap-1.5">
                          <span
                            className={`inline-flex items-center rounded-full border px-2 py-0.5 text-[11px] font-semibold ${speakerBadgeClass(msg.speakerRole)}`}
                          >
                            {t.ocr.speakerRoles[msg.speakerRole]}
                          </span>
                          {msg.isHumanEdited && (
                            <span className="inline-flex items-center gap-1 rounded-full border border-indigo-200 bg-indigo-50 px-2 py-0.5 text-[11px] font-medium text-indigo-700">
                              <Lock className="h-2.5 w-2.5" />
                              {t.ocr.lockedBadge}
                            </span>
                          )}
                        </div>

                        {isEditor && !isEditing && (
                          <div className="flex items-center gap-1" onClick={(e) => e.stopPropagation()}>
                            <button
                              type="button"
                              data-testid={`ocr-edit-btn-${msg.id}`}
                              onClick={() => startEdit(msg)}
                              className="inline-flex items-center gap-1 rounded-md border border-slate-200 px-2 py-1 text-[11px] text-slate-600 hover:bg-slate-50"
                            >
                              <Pencil className="h-3 w-3" />
                              {t.ocr.editBtn}
                            </button>
                            <button
                              type="button"
                              data-testid={`ocr-delete-btn-${msg.id}`}
                              onClick={() => void handleDeleteMessage(msg.id)}
                              className="inline-flex items-center gap-1 rounded-md border border-rose-200 px-2 py-1 text-[11px] text-rose-600 hover:bg-rose-50"
                            >
                              <Trash2 className="h-3 w-3" />
                              {t.ocr.deleteBtn}
                            </button>
                          </div>
                        )}
                      </div>

                      {isEditing ? (
                        <div className="mt-2 flex flex-col gap-2" onClick={(e) => e.stopPropagation()}>
                          <select
                            data-testid={`ocr-edit-speaker-${msg.id}`}
                            value={editRole}
                            onChange={(e) => setEditRole(e.target.value as SpeakerRole)}
                            className="w-fit rounded-lg border border-slate-200 bg-white px-2 py-1 text-xs"
                          >
                            {SPEAKER_ROLES.map((r) => (
                              <option key={r} value={r}>
                                {t.ocr.speakerRoles[r]}
                              </option>
                            ))}
                          </select>
                          <textarea
                            data-testid={`ocr-edit-text-${msg.id}`}
                            rows={2}
                            value={editText}
                            onChange={(e) => setEditText(e.target.value)}
                            className="w-full rounded-lg border border-slate-300 p-2 text-xs text-slate-900 focus:border-indigo-500 focus:outline-none"
                          />
                          <div className="flex justify-end gap-2">
                            <button
                              type="button"
                              onClick={() => setEditingMessageId(null)}
                              className="rounded-lg border border-slate-200 px-2.5 py-1 text-xs text-slate-600"
                            >
                              {t.ocr.cancelBtn}
                            </button>
                            <button
                              type="button"
                              data-testid={`ocr-save-edit-${msg.id}`}
                              onClick={() => void handleSaveEdit(msg.id)}
                              className="rounded-lg bg-indigo-600 px-2.5 py-1 text-xs font-medium text-white hover:bg-indigo-700"
                            >
                              {t.ocr.saveBtn}
                            </button>
                          </div>
                        </div>
                      ) : (
                        <p className="mt-2 whitespace-pre-wrap text-xs leading-relaxed text-slate-800">
                          {renderHighlightedText(msg.textContent, searchQuery)}
                        </p>
                      )}
                    </div>
                  </div>
                );
              })
            )}
          </div>
        </section>
      </div>

      {/* Force-Overwrite Secondary Confirmation Modal */}
      {forceConfirmShot && (
        <div
          data-testid="ocr-force-confirm-modal"
          className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/50 p-4"
        >
          <div className="w-full max-w-md rounded-2xl bg-white p-6 shadow-xl">
            <h3 className="text-base font-semibold text-slate-900">{t.ocr.forceConfirmTitle}</h3>
            <p className="mt-2 text-xs leading-relaxed text-slate-600">{t.ocr.forceConfirmDesc}</p>
            <p className="mt-2 rounded-lg bg-slate-50 px-3 py-1.5 font-mono text-xs text-slate-700">
              {forceConfirmShot.originalFileName}
            </p>
            <div className="mt-5 flex justify-end gap-2">
              <button
                type="button"
                onClick={() => setForceConfirmShot(null)}
                className="rounded-lg border border-slate-200 px-3.5 py-2 text-xs font-medium text-slate-700 hover:bg-slate-50"
              >
                {t.ocr.cancelBtn}
              </button>
              <button
                type="button"
                data-testid="ocr-force-confirm-submit"
                onClick={() => void handleRerun(forceConfirmShot.id, true)}
                className="rounded-lg bg-rose-600 px-3.5 py-2 text-xs font-medium text-white hover:bg-rose-700"
              >
                {t.ocr.forceConfirmSubmit}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
