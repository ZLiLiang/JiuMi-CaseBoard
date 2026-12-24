import type { Language } from '../i18n/translations';

export function exportOcrPdfUrl(caseId: number, lang: Language): string {
  return `/api/cases/${caseId}/exports/ocr-pdf?lang=${encodeURIComponent(lang)}`;
}

export function exportOcrDocxUrl(caseId: number, lang: Language): string {
  return `/api/cases/${caseId}/exports/ocr-docx?lang=${encodeURIComponent(lang)}`;
}

export function exportCaseBundleUrl(caseId: number, lang: Language): string {
  return `/api/cases/${caseId}/exports/bundle.zip?lang=${encodeURIComponent(lang)}`;
}

export function exportSummaryPdfUrl(caseId: number, lang: Language): string {
  return `/api/cases/${caseId}/exports/summary-pdf?lang=${encodeURIComponent(lang)}`;
}
