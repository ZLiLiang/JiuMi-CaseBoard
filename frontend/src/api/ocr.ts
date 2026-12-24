import type { EvidenceFile } from './cases';

export const SPEAKER_ROLES = ['HR', 'Employee', 'Timestamp', 'System'] as const;
export type SpeakerRole = (typeof SPEAKER_ROLES)[number];

export interface NormalizedBbox {
  x: number;
  y: number;
  w: number;
  h: number;
}

export interface ChatOcrMessage {
  id: number;
  caseId: number;
  evidenceFileId: number;
  sequenceNo: number;
  speakerRole: SpeakerRole;
  messageTimeText: string | null;
  textContent: string;
  confidence: number;
  bboxJson: string;
  isHumanEdited: boolean;
}

export interface OcrWorkbenchData {
  caseId: number;
  caseNo: string;
  employeeName: string;
  screenshots: EvidenceFile[];
  messages: ChatOcrMessage[];
}

export function parseBbox(bboxJson: string): NormalizedBbox | null {
  try {
    const parsed = JSON.parse(bboxJson) as Partial<NormalizedBbox>;
    if (
      typeof parsed.x === 'number' &&
      typeof parsed.y === 'number' &&
      typeof parsed.w === 'number' &&
      typeof parsed.h === 'number' &&
      parsed.w > 0 &&
      parsed.h > 0
    ) {
      return { x: parsed.x, y: parsed.y, w: parsed.w, h: parsed.h };
    }
  } catch {
    // ignore malformed bbox
  }
  return null;
}

async function parseJsonOrThrow<T>(res: Response): Promise<T> {
  if (!res.ok) {
    let message = `HTTP ${res.status}`;
    try {
      const data = (await res.json()) as { error?: string };
      if (data?.error) message = data.error;
    } catch {
      // ignore non-JSON
    }
    throw new Error(message);
  }
  return (await res.json()) as T;
}

export async function getOcrWorkbench(caseId: number): Promise<OcrWorkbenchData> {
  const res = await fetch(`/api/cases/${caseId}/ocr/workbench`, { credentials: 'include' });
  return parseJsonOrThrow<OcrWorkbenchData>(res);
}

export async function reorderOcrScreenshots(
  caseId: number,
  evidenceFileIds: number[],
): Promise<EvidenceFile[]> {
  const res = await fetch(`/api/cases/${caseId}/ocr/screenshots/reorder`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ evidenceFileIds }),
  });
  return parseJsonOrThrow<EvidenceFile[]>(res);
}

export async function rerunScreenshotOcr(
  caseId: number,
  evidenceId: number,
  forceOverwrite: boolean,
): Promise<void> {
  const res = await fetch(`/api/cases/${caseId}/ocr/screenshots/${evidenceId}/rerun`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ forceOverwrite }),
  });
  if (!res.ok) {
    throw new Error(`HTTP ${res.status}`);
  }
}

export async function updateOcrMessage(
  caseId: number,
  messageId: number,
  payload: {
    textContent: string;
    speakerRole: SpeakerRole;
    messageTimeText: string | null;
  },
): Promise<ChatOcrMessage> {
  const res = await fetch(`/api/cases/${caseId}/ocr/messages/${messageId}`, {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<ChatOcrMessage>(res);
}

export async function deleteOcrMessage(caseId: number, messageId: number): Promise<void> {
  const res = await fetch(`/api/cases/${caseId}/ocr/messages/${messageId}`, {
    method: 'DELETE',
    credentials: 'include',
  });
  if (!res.ok) {
    throw new Error(`HTTP ${res.status}`);
  }
}

export async function createOcrMessage(
  caseId: number,
  payload: {
    evidenceFileId: number;
    speakerRole: SpeakerRole;
    textContent: string;
    messageTimeText?: string | null;
    insertAfterSequenceNo?: number | null;
  },
): Promise<ChatOcrMessage> {
  const res = await fetch(`/api/cases/${caseId}/ocr/messages`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<ChatOcrMessage>(res);
}
