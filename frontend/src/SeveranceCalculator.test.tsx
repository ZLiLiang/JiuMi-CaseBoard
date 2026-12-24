import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { CaseDetail, CaseSummary } from './api/cases';

function jsonResponse(data: unknown, status = 200) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

const defaultConfig = {
  id: 1,
  localThreeTimesAvgWageCap: 36000,
  defaultRoundingRule: 'StatutoryHalfYear',
  defaultApplyWageCap: true,
  defaultApplyTwelveYearCap: true,
  defaultApplyNoticePayCap: false,
  updatedAt: '2026-12-20T08:00:00Z',
};

const sampleCases: CaseSummary[] = [
  {
    id: 1,
    caseNo: '2026-ER-001',
    employeeName: 'Zhang Wei',
    employeeCode: 'EMP-001',
    tenureYears: 3.5,
    department: 'R&D',
    category: 'MutualSeparation',
    stage: 'Negotiation',
    keyDeadline: null,
    estimatedSeverance: null,
    summary: 'Negotiation in progress',
    evidenceCount: 0,
    chatScreenshotCount: 0,
    timelineCount: 0,
    createdAt: '2026-12-18T08:00:00Z',
    updatedAt: '2026-12-20T08:00:00Z',
  },
];

const savedSnapshot = {
  input: {
    monthlyWage: 45000,
    tenureYears: 4.5,
    mode: 'NPlusOne',
    customMultiplier: null,
    roundingRule: 'StatutoryHalfYear',
    threeTimesAvgWageCap: 36000,
    applyWageCap: true,
    applyTwelveYearCap: true,
    applyNoticePayCap: false,
    customAdjustment: 5000,
    adjustmentNote: 'Transition bonus',
  },
  result: {
    rawMonthlyWage: 45000,
    effectiveBaseWage: 36000,
    wageCapApplied: true,
    threeTimesAvgWageCap: 36000,
    rawTenureYears: 4.5,
    roundedTenure: 5,
    effectiveTenureN: 5,
    twelveYearCapApplied: false,
    mode: 'NPlusOne',
    multiplier: 1,
    statutorySeverance: 180000,
    noticePayBaseWage: 45000,
    noticePayCapApplied: false,
    noticePay: 45000,
    customAdjustment: 5000,
    adjustmentNote: 'Transition bonus',
    grandTotal: 230000,
    breakdownItems: [
      { key: 'statutorySeverance', formula: '36,000.00 × 5 × 1', amount: 180000 },
      { key: 'noticePay', formula: '45,000.00 × 1', amount: 45000 },
      { key: 'customAdjustment', formula: 'Transition bonus', amount: 5000 },
    ],
  },
  calculatedAt: '2026-12-21T08:00:00Z',
};

const sampleCaseWithSnapshot: CaseDetail = {
  id: 1,
  caseNo: '2026-ER-001',
  employeeName: 'Zhang Wei',
  employeeCode: 'EMP-001',
  tenureYears: 4.5,
  department: 'R&D',
  category: 'MutualSeparation',
  stage: 'Negotiation',
  keyDeadline: null,
  estimatedSeverance: 230000,
  severanceSnapshotJson: JSON.stringify(savedSnapshot),
  summary: 'Negotiation in progress',
  createdAt: '2026-12-18T08:00:00Z',
  updatedAt: '2026-12-21T08:00:00Z',
  timelineEvents: [],
  evidenceFiles: [],
};

describe('Configurable Severance Calculator (Standalone & Workspace Embedded)', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('Standalone route performs live calculation, saves global defaults, and backfills selected case', async () => {
    let configState = { ...defaultConfig };
    let backfillCalled = false;

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (method === 'GET' && url === '/api/auth/me') {
        return jsonResponse({ username: 'hr', role: 'Editor' });
      }
      if (method === 'GET' && url === '/api/severance/config') {
        return jsonResponse(configState);
      }
      if (method === 'PUT' && url === '/api/severance/config') {
        const body = JSON.parse(String(init?.body ?? '{}'));
        configState = { ...configState, ...body, updatedAt: '2026-12-22T08:00:00Z' };
        return jsonResponse(configState);
      }
      if (method === 'GET' && url === '/api/cases') {
        return jsonResponse(sampleCases);
      }
      if (method === 'POST' && url === '/api/cases/1/severance/backfill') {
        backfillCalled = true;
        const body = JSON.parse(String(init?.body ?? '{}'));
        expect(body.monthlyWage).toBe(50000);
        expect(body.tenureYears).toBe(3.5);
        expect(body.mode).toBe('NPlusOne');
        expect(body.applyNoticePayCap).toBe(true);
        return jsonResponse({
          case: { ...sampleCaseWithSnapshot, estimatedSeverance: 180000 },
          snapshot: { ...savedSnapshot, result: { ...savedSnapshot.result, grandTotal: 180000 } },
        });
      }
      throw new Error(`Unexpected fetch: ${method} ${url}`);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/severance']}>
        <App />
      </MemoryRouter>,
    );

    const wageInput = await screen.findByLabelText(/税前月薪/i);
    await user.clear(wageInput);
    await user.type(wageInput, '50000');

    const tenureInput = screen.getByLabelText(/司龄（年）/i);
    await user.clear(tenureInput);
    await user.type(tenureInput, '3.5');

    // Switch mode to N+1
    await user.click(screen.getByRole('button', { name: /^N\+1$/i }));

    // Uncapped notice pay: 36,000 * 4 + 50,000 = 194,000
    expect(screen.getByTestId('severance-grand-total')).toHaveTextContent('194,000');

    // Toggle +1 notice-pay cap ON: 36,000 * 4 + 36,000 = 180,000
    await user.click(screen.getByLabelText(/代通知金.*封顶/i));
    expect(screen.getByTestId('severance-grand-total')).toHaveTextContent('180,000');

    // Open global defaults drawer and save updated cap
    await user.click(screen.getByRole('button', { name: /全局默认参数/i }));
    const defaultCapInput = screen.getByLabelText(/默认.*三倍社平封顶/i);
    await user.clear(defaultCapInput);
    await user.type(defaultCapInput, '40000');
    await user.click(screen.getByRole('button', { name: /保存默认配置/i }));
    expect(await screen.findByText(/默认配置已保存/i)).toBeInTheDocument();

    // Select a case and backfill
    await user.selectOptions(screen.getByLabelText(/选择回填案件/i), '1');
    await user.click(screen.getByRole('button', { name: /一键回填至案件/i }));

    await waitFor(() => {
      expect(backfillCalled).toBe(true);
    });
    expect(await screen.findByText(/已回填至案件/i)).toBeInTheDocument();
  });

  it('Embedded Workspace calculator restores saved snapshot and updates case on backfill', async () => {
    let currentCase = structuredClone(sampleCaseWithSnapshot);

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (method === 'GET' && url === '/api/auth/me') {
        return jsonResponse({ username: 'hr', role: 'Editor' });
      }
      if (method === 'GET' && url === '/api/cases/1') {
        return jsonResponse(currentCase);
      }
      if (method === 'GET' && url === '/api/severance/config') {
        return jsonResponse(defaultConfig);
      }
      if (method === 'POST' && url === '/api/cases/1/severance/backfill') {
        const updatedCase: CaseDetail = {
          ...currentCase,
          estimatedSeverance: 240000,
        };
        currentCase = updatedCase;
        return jsonResponse({
          case: updatedCase,
          snapshot: { ...savedSnapshot, result: { ...savedSnapshot.result, grandTotal: 240000 } },
        });
      }
      throw new Error(`Unexpected fetch: ${method} ${url}`);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/cases/1']}>
        <App />
      </MemoryRouter>,
    );

    // Restores snapshot: 230,000 total and Transition bonus note
    expect(await screen.findByTestId('severance-grand-total')).toHaveTextContent('230,000');
    expect(screen.getByDisplayValue('45000')).toBeInTheDocument();
    expect(screen.getByDisplayValue('Transition bonus')).toBeInTheDocument();

    // Update custom adjustment from 5000 to 15000 -> total becomes 240,000
    const adjInput = screen.getByLabelText(/自定义加减项/i);
    await user.clear(adjInput);
    await user.type(adjInput, '15000');
    expect(screen.getByTestId('severance-grand-total')).toHaveTextContent('240,000');

    // Backfill updates case summary display
    await user.click(screen.getByRole('button', { name: /一键回填至案件/i }));
    expect(await screen.findByText(/已回填至案件/i)).toBeInTheDocument();
    expect(screen.getByText(/¥240,000/)).toBeInTheDocument();
  });

  it('Viewer cannot save global defaults or backfill, and zh/en language switching updates all labels', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (method === 'GET' && url === '/api/auth/me') {
        return jsonResponse({ username: 'viewer', role: 'Viewer' });
      }
      if (method === 'GET' && url === '/api/severance/config') {
        return jsonResponse(defaultConfig);
      }
      if (method === 'GET' && url === '/api/cases') {
        return jsonResponse(sampleCases);
      }
      throw new Error(`Unexpected fetch: ${method} ${url}`);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/severance']}>
        <App />
      </MemoryRouter>,
    );

    expect(await screen.findByLabelText(/税前月薪/i)).toBeInTheDocument();

    // Backfill button hidden for Viewer
    expect(screen.queryByRole('button', { name: /一键回填至案件/i })).not.toBeInTheDocument();

    // Global defaults panel is read-only for Viewer (no Save button)
    await user.click(screen.getByRole('button', { name: /全局默认参数/i }));
    expect(screen.queryByRole('button', { name: /保存默认配置/i })).not.toBeInTheDocument();

    // Switch to English
    await user.click(screen.getByRole('button', { name: /^EN$/i }));
    expect(screen.getByRole('heading', { name: /Severance Calculator/i })).toBeInTheDocument();
    expect(screen.getByLabelText(/Monthly Gross Wage/i)).toBeInTheDocument();
    expect(screen.getByText(/Formula Breakdown/i)).toBeInTheDocument();
  });
});
