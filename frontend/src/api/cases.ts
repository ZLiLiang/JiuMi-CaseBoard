export const CASE_STAGES = [
  'Intake',
  'Investigation',
  'Negotiation',
  'Arbitration',
  'Closed',
] as const;

export type CaseStage = (typeof CASE_STAGES)[number];

export const CASE_CATEGORIES = [
  'MutualSeparation',
  'PerformanceDispute',
  'DisciplinaryInvestigation',
  'LaborArbitration',
  'ContractRenewal',
  'Other',
] as const;

export type CaseCategory = (typeof CASE_CATEGORIES)[number];

export type OcrStatus = 'None' | 'Pending' | 'Processing' | 'Completed' | 'Failed';

export interface TimelineEvent {
  id: number;
  caseId: number;
  eventDate: string;
  description: string;
  linkedEvidenceId: number | null;
  linkedEvidenceFileName: string | null;
  isUrgent: boolean;
  createdAt: string;
}

export interface EvidenceFile {
  id: number;
  caseId: number;
  originalFileName: string;
  storageRelativePath: string;
  sha256Hash: string;
  fileSize: number;
  contentType: string;
  isChatScreenshot: boolean;
  ocrStatus: OcrStatus;
  ocrError: string | null;
  sortOrder: number;
  isArchived: boolean;
  uploadedAt: string;
}

export interface CaseSummary {
  id: number;
  caseNo: string;
  employeeName: string;
  employeeCode: string;
  tenureYears: number;
  department: string;
  category: CaseCategory;
  stage: CaseStage;
  keyDeadline: string | null;
  estimatedSeverance: number | null;
  summary: string;
  evidenceCount: number;
  chatScreenshotCount: number;
  timelineCount: number;
  createdAt: string;
  updatedAt: string;
}

export interface CaseDetail {
  id: number;
  caseNo: string;
  employeeName: string;
  employeeCode: string;
  tenureYears: number;
  department: string;
  category: CaseCategory;
  stage: CaseStage;
  keyDeadline: string | null;
  estimatedSeverance: number | null;
  severanceSnapshotJson: string | null;
  summary: string;
  createdAt: string;
  updatedAt: string;
  timelineEvents: TimelineEvent[];
  evidenceFiles: EvidenceFile[];
}

export interface UpsertCasePayload {
  employeeName: string;
  employeeCode: string;
  tenureYears: number;
  department: string;
  category: CaseCategory;
  stage: CaseStage;
  keyDeadline: string | null;
  summary: string;
}

export interface UpsertTimelinePayload {
  eventDate: string;
  description: string;
  linkedEvidenceId: number | null;
  isUrgent: boolean;
}

async function parseJsonOrThrow<T>(res: Response): Promise<T> {
  if (!res.ok) {
    let message = `HTTP ${res.status}`;
    try {
      const data = (await res.json()) as { error?: string };
      if (data?.error) message = data.error;
    } catch {
      // ignore non-JSON error body
    }
    throw new Error(message);
  }
  return (await res.json()) as T;
}

export async function listCases(stage?: CaseStage): Promise<CaseSummary[]> {
  const qs = stage ? `?stage=${encodeURIComponent(stage)}` : '';
  const res = await fetch(`/api/cases${qs}`, { credentials: 'include' });
  return parseJsonOrThrow<CaseSummary[]>(res);
}

export async function getCase(id: number): Promise<CaseDetail> {
  const res = await fetch(`/api/cases/${id}`, { credentials: 'include' });
  return parseJsonOrThrow<CaseDetail>(res);
}

export async function createCase(payload: UpsertCasePayload): Promise<CaseDetail> {
  const res = await fetch('/api/cases', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<CaseDetail>(res);
}

export async function updateCase(id: number, payload: UpsertCasePayload): Promise<CaseDetail> {
  const res = await fetch(`/api/cases/${id}`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<CaseDetail>(res);
}

export async function updateCaseStage(id: number, stage: CaseStage): Promise<CaseSummary> {
  const res = await fetch(`/api/cases/${id}/stage`, {
    method: 'PATCH',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ stage }),
  });
  return parseJsonOrThrow<CaseSummary>(res);
}

export async function uploadEvidence(
  caseId: number,
  files: File[],
  isChatScreenshot: boolean,
): Promise<EvidenceFile[]> {
  const formData = new FormData();
  for (const file of files) {
    formData.append('files', file);
  }
  formData.append('isChatScreenshot', String(isChatScreenshot));

  const res = await fetch(`/api/cases/${caseId}/evidence`, {
    method: 'POST',
    credentials: 'include',
    body: formData,
  });
  return parseJsonOrThrow<EvidenceFile[]>(res);
}

export async function archiveEvidence(caseId: number, evidenceId: number): Promise<void> {
  const res = await fetch(`/api/cases/${caseId}/evidence/${evidenceId}`, {
    method: 'DELETE',
    credentials: 'include',
  });
  if (!res.ok) {
    throw new Error(`HTTP ${res.status}`);
  }
}

export async function addTimelineEvent(
  caseId: number,
  payload: UpsertTimelinePayload,
): Promise<TimelineEvent> {
  const res = await fetch(`/api/cases/${caseId}/timeline`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<TimelineEvent>(res);
}

export async function updateTimelineEvent(
  caseId: number,
  eventId: number,
  payload: UpsertTimelinePayload,
): Promise<TimelineEvent> {
  const res = await fetch(`/api/cases/${caseId}/timeline/${eventId}`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<TimelineEvent>(res);
}

export async function deleteTimelineEvent(caseId: number, eventId: number): Promise<void> {
  const res = await fetch(`/api/cases/${caseId}/timeline/${eventId}`, {
    method: 'DELETE',
    credentials: 'include',
  });
  if (!res.ok) {
    throw new Error(`HTTP ${res.status}`);
  }
}

export function evidenceContentUrl(caseId: number, evidenceId: number): string {
  return `/api/cases/${caseId}/evidence/${evidenceId}/content`;
}

export function evidenceDownloadUrl(caseId: number, evidenceId: number): string {
  return `/api/cases/${caseId}/evidence/${evidenceId}/download`;
}

export interface DeadlineUrgency {
  level: 'overdue' | 'urgent' | 'normal';
  daysRemaining: number;
}

export function getDeadlineUrgency(
  keyDeadline: string | null,
  stage: CaseStage,
): DeadlineUrgency | null {
  if (!keyDeadline || stage === 'Closed') return null;
  const today = new Date();
  const startOfToday = Date.UTC(today.getUTCFullYear(), today.getUTCMonth(), today.getUTCDate());
  const parts = keyDeadline.split('-').map(Number);
  if (parts.length !== 3 || parts.some(Number.isNaN)) return null;
  const deadlineUtc = Date.UTC(parts[0], parts[1] - 1, parts[2]);
  const daysRemaining = Math.round((deadlineUtc - startOfToday) / 86400000);

  if (daysRemaining < 0) return { level: 'overdue', daysRemaining };
  if (daysRemaining <= 7) return { level: 'urgent', daysRemaining };
  return { level: 'normal', daysRemaining };
}

export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}
