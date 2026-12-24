import type { CaseDetail } from './cases';

export const SEVERANCE_MODES = ['N', 'NPlusOne', 'TwoN', 'Custom'] as const;
export type SeveranceMode = (typeof SEVERANCE_MODES)[number];

export const TENURE_ROUNDING_RULES = ['StatutoryHalfYear', 'Exact', 'Ceiling'] as const;
export type TenureRoundingRule = (typeof TENURE_ROUNDING_RULES)[number];

export interface SeveranceConfig {
  id: number;
  localThreeTimesAvgWageCap: number;
  defaultRoundingRule: TenureRoundingRule;
  defaultApplyWageCap: boolean;
  defaultApplyTwelveYearCap: boolean;
  defaultApplyNoticePayCap: boolean;
  updatedAt: string;
}

export interface UpdateSeveranceConfigPayload {
  localThreeTimesAvgWageCap: number;
  defaultRoundingRule: TenureRoundingRule;
  defaultApplyWageCap: boolean;
  defaultApplyTwelveYearCap: boolean;
  defaultApplyNoticePayCap: boolean;
}

export interface SeveranceCalculationInput {
  monthlyWage: number;
  tenureYears: number;
  mode: SeveranceMode;
  customMultiplier: number | null;
  roundingRule: TenureRoundingRule;
  threeTimesAvgWageCap: number;
  applyWageCap: boolean;
  applyTwelveYearCap: boolean;
  applyNoticePayCap: boolean;
  customAdjustment: number;
  adjustmentNote: string | null;
}

export interface SeveranceBreakdownItem {
  key: 'statutorySeverance' | 'noticePay' | 'customAdjustment' | string;
  formula: string;
  amount: number;
}

export interface SeveranceCalculationResult {
  rawMonthlyWage: number;
  effectiveBaseWage: number;
  wageCapApplied: boolean;
  threeTimesAvgWageCap: number;
  rawTenureYears: number;
  roundedTenure: number;
  effectiveTenureN: number;
  twelveYearCapApplied: boolean;
  mode: SeveranceMode;
  multiplier: number;
  statutorySeverance: number;
  noticePayBaseWage: number;
  noticePayCapApplied: boolean;
  noticePay: number;
  customAdjustment: number;
  adjustmentNote: string | null;
  grandTotal: number;
  breakdownItems: SeveranceBreakdownItem[];
}

export interface SeveranceSnapshot {
  input: SeveranceCalculationInput;
  result: SeveranceCalculationResult;
  calculatedAt: string;
}

export interface CalculateSeveranceResponse {
  input: SeveranceCalculationInput;
  result: SeveranceCalculationResult;
}

export interface BackfillSeveranceResponse {
  case: CaseDetail;
  snapshot: SeveranceSnapshot;
}

export const FALLBACK_SEVERANCE_CONFIG: SeveranceConfig = {
  id: 0,
  localThreeTimesAvgWageCap: 36000,
  defaultRoundingRule: 'StatutoryHalfYear',
  defaultApplyWageCap: true,
  defaultApplyTwelveYearCap: true,
  defaultApplyNoticePayCap: false,
  updatedAt: '',
};

async function parseJsonOrThrow<T>(res: Response): Promise<T> {
  if (!res.ok) {
    let message = `HTTP ${res.status}`;
    try {
      const data = (await res.json()) as { error?: string };
      if (data?.error) message = data.error;
    } catch {
      // ignore
    }
    throw new Error(message);
  }
  return (await res.json()) as T;
}

export async function getSeveranceConfig(): Promise<SeveranceConfig> {
  const res = await fetch('/api/severance/config', { credentials: 'include' });
  return parseJsonOrThrow<SeveranceConfig>(res);
}

export async function updateSeveranceConfig(
  payload: UpdateSeveranceConfigPayload,
): Promise<SeveranceConfig> {
  const res = await fetch('/api/severance/config', {
    method: 'PUT',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<SeveranceConfig>(res);
}

export async function calculateSeveranceApi(
  payload: SeveranceCalculationInput,
): Promise<CalculateSeveranceResponse> {
  const res = await fetch('/api/severance/calculate', {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<CalculateSeveranceResponse>(res);
}

export async function backfillCaseSeverance(
  caseId: number,
  payload: SeveranceCalculationInput,
): Promise<BackfillSeveranceResponse> {
  const res = await fetch(`/api/cases/${caseId}/severance/backfill`, {
    method: 'POST',
    credentials: 'include',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(payload),
  });
  return parseJsonOrThrow<BackfillSeveranceResponse>(res);
}

export function parseSeveranceSnapshot(json: string | null | undefined): SeveranceSnapshot | null {
  if (!json) return null;
  try {
    const parsed = JSON.parse(json) as Partial<SeveranceSnapshot>;
    if (parsed && parsed.input && parsed.result) {
      return parsed as SeveranceSnapshot;
    }
    return null;
  } catch {
    return null;
  }
}

function round2(value: number): number {
  const factor = 100;
  return Math.round((value + Number.EPSILON) * factor) / factor;
}

function formatMoney(value: number): string {
  return value.toLocaleString('en-US', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
}

function formatNumber(value: number): string {
  return Number(value.toFixed(2)).toString();
}

export function roundTenureLocal(tenureYears: number, rule: TenureRoundingRule): number {
  const safe = Math.max(0, Number.isFinite(tenureYears) ? tenureYears : 0);
  if (rule === 'Exact') {
    return round2(safe);
  }
  if (rule === 'Ceiling') {
    return Math.ceil(safe);
  }
  // StatutoryHalfYear
  const floor = Math.floor(safe);
  const fraction = Number((safe - floor).toFixed(6));
  if (fraction === 0) return floor;
  return fraction < 0.5 ? floor + 0.5 : floor + 1.0;
}

export function calculateSeveranceLocal(input: SeveranceCalculationInput): SeveranceCalculationResult {
  const monthlyWage = Math.max(0, Number.isFinite(input.monthlyWage) ? input.monthlyWage : 0);
  const tenureYears = Math.max(0, Number.isFinite(input.tenureYears) ? input.tenureYears : 0);
  const cap = Math.max(0, Number.isFinite(input.threeTimesAvgWageCap) ? input.threeTimesAvgWageCap : 0);
  const customAdjustment = Number.isFinite(input.customAdjustment) ? round2(input.customAdjustment) : 0;

  const roundedTenure = roundTenureLocal(tenureYears, input.roundingRule);
  const twelveYearCapApplied = input.applyTwelveYearCap && roundedTenure > 12;
  const effectiveTenureN = twelveYearCapApplied ? 12 : roundedTenure;

  const wageCapApplied = input.applyWageCap && cap > 0 && monthlyWage > cap;
  const effectiveBaseWage = wageCapApplied ? cap : monthlyWage;

  let multiplier = 1;
  if (input.mode === 'TwoN') multiplier = 2;
  else if (input.mode === 'Custom') {
    multiplier = Math.max(0, Number.isFinite(input.customMultiplier ?? NaN) ? (input.customMultiplier as number) : 0);
  }

  const statutorySeverance = round2(effectiveBaseWage * effectiveTenureN * multiplier);

  let noticePayCapApplied = false;
  let noticePayBaseWage = 0;
  let noticePay = 0;
  if (input.mode === 'NPlusOne') {
    noticePayCapApplied = input.applyNoticePayCap && cap > 0 && monthlyWage > cap;
    noticePayBaseWage = noticePayCapApplied ? cap : monthlyWage;
    noticePay = round2(noticePayBaseWage);
  }

  const grandTotal = round2(statutorySeverance + noticePay + customAdjustment);
  const note = input.adjustmentNote?.trim() ? input.adjustmentNote.trim() : null;

  const breakdownItems: SeveranceBreakdownItem[] = [
    {
      key: 'statutorySeverance',
      formula: `${formatMoney(effectiveBaseWage)} × ${formatNumber(effectiveTenureN)} × ${formatNumber(multiplier)}`,
      amount: statutorySeverance,
    },
  ];

  if (input.mode === 'NPlusOne') {
    breakdownItems.push({
      key: 'noticePay',
      formula: `${formatMoney(noticePayBaseWage)} × 1`,
      amount: noticePay,
    });
  }

  if (customAdjustment !== 0 || note !== null) {
    breakdownItems.push({
      key: 'customAdjustment',
      formula: note ?? (customAdjustment >= 0 ? `+${formatMoney(customAdjustment)}` : formatMoney(customAdjustment)),
      amount: customAdjustment,
    });
  }

  return {
    rawMonthlyWage: round2(monthlyWage),
    effectiveBaseWage: round2(effectiveBaseWage),
    wageCapApplied,
    threeTimesAvgWageCap: round2(cap),
    rawTenureYears: tenureYears,
    roundedTenure,
    effectiveTenureN,
    twelveYearCapApplied,
    mode: input.mode,
    multiplier,
    statutorySeverance,
    noticePayBaseWage: round2(noticePayBaseWage),
    noticePayCapApplied,
    noticePay,
    customAdjustment,
    adjustmentNote: note,
    grandTotal,
    breakdownItems,
  };
}
