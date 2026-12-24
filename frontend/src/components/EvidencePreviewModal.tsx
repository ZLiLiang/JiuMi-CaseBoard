import { useEffect, useState } from 'react';
import mammoth from 'mammoth';
import { Download, FileText, ShieldCheck, X } from 'lucide-react';
import {
  type EvidenceFile,
  evidenceContentUrl,
  evidenceDownloadUrl,
  formatFileSize,
} from '../api/cases';
import { useI18n } from '../i18n/I18nContext';

interface EvidencePreviewModalProps {
  caseId: number;
  evidence: EvidenceFile;
  onClose: () => void;
}

function sanitizeMammothHtml(rawHtml: string): string {
  // Strip any unexpected script/iframe/event-handler attributes for read-only safety
  return rawHtml
    .replace(/<script[\s\S]*?>[\s\S]*?<\/script>/gi, '')
    .replace(/<iframe[\s\S]*?>[\s\S]*?<\/iframe>/gi, '')
    .replace(/\son\w+="[^"]*"/gi, '')
    .replace(/\son\w+='[^']*'/gi, '');
}

export function EvidencePreviewModal({ caseId, evidence, onClose }: EvidencePreviewModalProps) {
  const { t } = useI18n();
  const [docxHtml, setDocxHtml] = useState<string | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const isImage = evidence.contentType.startsWith('image/');
  const isPdf = evidence.contentType === 'application/pdf';
  const isDocx =
    evidence.contentType ===
      'application/vnd.openxmlformats-officedocument.wordprocessingml.document' ||
    evidence.originalFileName.toLowerCase().endsWith('.docx');

  const contentUrl = evidenceContentUrl(caseId, evidence.id);
  const downloadUrl = evidenceDownloadUrl(caseId, evidence.id);

  useEffect(() => {
    if (!isDocx) return;
    let cancelled = false;
    setLoading(true);
    setError(null);

    (async () => {
      try {
        const res = await fetch(contentUrl, { credentials: 'include' });
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        const arrayBuffer = await res.arrayBuffer();
        const result = await mammoth.convertToHtml({ arrayBuffer });
        if (!cancelled) {
          setDocxHtml(sanitizeMammothHtml(result.value));
        }
      } catch {
        if (!cancelled) {
          setError(t.workspace.previewError);
        }
      } finally {
        if (!cancelled) {
          setLoading(false);
        }
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [contentUrl, isDocx, t.workspace.previewError]);

  return (
    <div
      className="fixed inset-0 z-50 flex items-center justify-center bg-slate-900/60 p-4 backdrop-blur-xs"
      role="dialog"
      aria-modal="true"
      aria-label={t.workspace.previewModalTitle}
    >
      <div className="flex max-h-[90vh] w-full max-w-4xl flex-col overflow-hidden rounded-2xl bg-white shadow-xl border border-slate-200">
        <div className="flex items-center justify-between gap-4 border-b border-slate-200 px-6 py-4">
          <div className="min-w-0">
            <div className="flex items-center gap-2">
              <FileText className="h-4 w-4 shrink-0 text-slate-500" />
              <h2 className="truncate text-base font-semibold text-slate-900">
                {evidence.originalFileName}
              </h2>
            </div>
            <div className="mt-1 flex flex-wrap items-center gap-3 text-xs text-slate-500">
              <span>{formatFileSize(evidence.fileSize)}</span>
              <span className="font-mono" title={evidence.sha256Hash}>
                SHA-256: {evidence.sha256Hash.slice(0, 16)}…
              </span>
            </div>
          </div>

          <div className="flex items-center gap-2 shrink-0">
            <a
              href={downloadUrl}
              download={evidence.originalFileName}
              className="inline-flex items-center gap-1.5 rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50"
            >
              <Download className="h-3.5 w-3.5" />
              <span>{t.workspace.downloadBtn}</span>
            </a>
            <button
              type="button"
              onClick={onClose}
              className="inline-flex items-center gap-1 rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-100 cursor-pointer"
            >
              <X className="h-3.5 w-3.5" />
              <span>{t.workspace.closeBtn}</span>
            </button>
          </div>
        </div>

        <div className="flex-1 overflow-auto bg-slate-50 p-6">
          {isImage && (
            <div className="flex justify-center">
              <img
                src={contentUrl}
                alt={evidence.originalFileName}
                className="max-h-[70vh] max-w-full rounded-lg border border-slate-200 bg-white object-contain shadow-xs"
              />
            </div>
          )}

          {isPdf && (
            <iframe
              src={contentUrl}
              title={evidence.originalFileName}
              className="h-[70vh] w-full rounded-lg border border-slate-200 bg-white"
            />
          )}

          {isDocx && (
            <div className="space-y-3">
              <div className="flex items-center gap-2 rounded-lg bg-blue-50 px-3 py-2 text-xs text-blue-800 border border-blue-100">
                <ShieldCheck className="h-4 w-4 shrink-0" />
                <span>{t.workspace.docxReadOnlyBanner}</span>
              </div>

              {loading && (
                <div className="py-12 text-center text-sm text-slate-500">
                  {t.workspace.previewLoading}
                </div>
              )}

              {error && (
                <div className="rounded-lg bg-red-50 p-4 text-sm text-red-700 border border-red-200">
                  {error}
                </div>
              )}

              {!loading && !error && docxHtml !== null && (
                <div
                  className="prose prose-sm max-w-none rounded-xl border border-slate-200 bg-white p-6 text-slate-800 shadow-xs"
                  dangerouslySetInnerHTML={{ __html: docxHtml }}
                />
              )}
            </div>
          )}
        </div>
      </div>
    </div>
  );
}
