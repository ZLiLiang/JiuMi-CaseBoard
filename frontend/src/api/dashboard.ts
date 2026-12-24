import type { CaseCategory, CaseStage } from './cases';
import { parseJsonOrThrow } from './http';

export interface StageCount {
  stage: CaseStage;
  count: number;
}

export interface DashboardCaseItem {
  id: number;
  caseNo: string;
  employeeName: string;
  employeeCode: string;
  department: string;
  category: CaseCategory;
  stage: CaseStage;
  keyDeadline: string | null;
  daysUntilDeadline: number | null;
  isUrgentDeadline: boolean;
  estimatedSeverance: number | null;
  hasChatScreenshots: boolean;
  updatedAt: string;
}

export interface DashboardResponse {
  activeCasesCount: number;
  urgentDeadlinesCount: number;
  closedThisYearCount: number;
  totalActiveEstimatedSeverance: number;
  stageDistribution: StageCount[];
  cases: DashboardCaseItem[];
}

export interface DemoResetResult {
  casesSeeded: number;
  screenshotsSeeded: number;
}

export async function getDashboard(): Promise<DashboardResponse> {
  const res = await fetch('/api/dashboard', { credentials: 'include' });
  return parseJsonOrThrow<DashboardResponse>(res);
}

export async function resetDemoData(): Promise<DemoResetResult> {
  const res = await fetch('/api/demo/reset', {
    method: 'POST',
    credentials: 'include',
  });
  return parseJsonOrThrow<DemoResetResult>(res);
}

export async function clearAllData(): Promise<{ cleared: boolean }> {
  const res = await fetch('/api/demo/clear', {
    method: 'POST',
    credentials: 'include',
  });
  return parseJsonOrThrow<{ cleared: boolean }>(res);
}
