import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';

const SAMPLE_DASHBOARD = {
  activeCasesCount: 3,
  urgentDeadlinesCount: 2,
  closedThisYearCount: 1,
  totalActiveEstimatedSeverance: 499400,
  stageDistribution: [
    { stage: 'Intake', count: 0 },
    { stage: 'Investigation', count: 1 },
    { stage: 'Negotiation', count: 1 },
    { stage: 'Arbitration', count: 1 },
    { stage: 'Closed', count: 1 },
  ],
  cases: [
    {
      id: 1,
      caseNo: '2026-ER-001',
      employeeName: '陈晨 / Chen Chen',
      employeeCode: 'EMP-1001',
      department: 'R&D',
      category: 'DisciplinaryInvestigation',
      stage: 'Investigation',
      keyDeadline: '2026-12-27',
      daysUntilDeadline: 3,
      isUrgentDeadline: true,
      estimatedSeverance: 120000,
      hasChatScreenshots: true,
      updatedAt: '2026-12-24T00:00:00Z',
    },
    {
      id: 2,
      caseNo: '2026-ER-002',
      employeeName: '林岚 / Lin Lan',
      employeeCode: 'EMP-1002',
      department: 'Sales',
      category: 'MutualSeparation',
      stage: 'Negotiation',
      keyDeadline: '2026-12-29',
      daysUntilDeadline: 5,
      isUrgentDeadline: true,
      estimatedSeverance: 79400,
      hasChatScreenshots: false,
      updatedAt: '2026-12-23T18:00:00Z',
    },
    {
      id: 3,
      caseNo: '2026-ER-003',
      employeeName: '周明 / Zhou Ming',
      employeeCode: 'EMP-1003',
      department: 'Operations',
      category: 'LaborArbitration',
      stage: 'Arbitration',
      keyDeadline: '2027-01-13',
      daysUntilDeadline: 20,
      isUrgentDeadline: false,
      estimatedSeverance: 300000,
      hasChatScreenshots: false,
      updatedAt: '2026-12-23T00:00:00Z',
    },
    {
      id: 4,
      caseNo: '2026-ER-004',
      employeeName: '王宁 / Wang Ning',
      employeeCode: 'EMP-1004',
      department: 'Finance',
      category: 'ContractRenewal',
      stage: 'Closed',
      keyDeadline: '2026-12-12',
      daysUntilDeadline: -12,
      isUrgentDeadline: false,
      estimatedSeverance: 40000,
      hasChatScreenshots: false,
      updatedAt: '2026-12-14T00:00:00Z',
    },
  ],
};

const EMPTY_DASHBOARD = {
  activeCasesCount: 0,
  urgentDeadlinesCount: 0,
  closedThisYearCount: 0,
  totalActiveEstimatedSeverance: 0,
  stageDistribution: [
    { stage: 'Intake', count: 0 },
    { stage: 'Investigation', count: 0 },
    { stage: 'Negotiation', count: 0 },
    { stage: 'Arbitration', count: 0 },
    { stage: 'Closed', count: 0 },
  ],
  cases: [],
};

function mockFetch(
  handlers: Record<string, (init?: RequestInit) => Response | Promise<Response>>,
) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
    const method = (init?.method ?? 'GET').toUpperCase();
    const key = `${method} ${url}`;
    const handler = handlers[key];
    if (!handler) {
      throw new Error(`Unexpected fetch: ${key}`);
    }
    return handler(init);
  });
}

describe('Overview Dashboard & Demo Controls', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders 4 KPI cards, filters table by clicking 5-stage distribution bar, highlights urgent deadlines, provides timeline & OCR PDF links, and toggles zh/en', async () => {
    mockFetch({
      'GET /api/auth/me': () =>
        new Response(JSON.stringify({ username: 'hr', role: 'Editor' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        }),
      'GET /api/dashboard': () =>
        new Response(JSON.stringify(SAMPLE_DASHBOARD), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        }),
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    // 4 KPI cards in Chinese by default
    await waitFor(() => {
      expect(screen.getByTestId('kpi-active-cases')).toHaveTextContent('3');
    });
    expect(screen.getByTestId('kpi-urgent-deadlines')).toHaveTextContent('2');
    expect(screen.getByTestId('kpi-closed-this-year')).toHaveTextContent('1');
    expect(screen.getByTestId('kpi-total-severance')).toHaveTextContent('499,400');

    // Urgent red countdown badges on urgent cases
    const urgentBadges = screen.getAllByTestId('urgent-deadline-badge');
    expect(urgentBadges.length).toBe(2);
    expect(urgentBadges[0]).toHaveTextContent(/3/);

    // Direct links to timeline and OCR PDF export
    const timelineLinks = screen.getAllByRole('link', { name: /时间轴/i });
    expect(timelineLinks[0]).toHaveAttribute('href', '/cases/1#timeline');

    const pdfLinks = screen.getAllByRole('link', { name: /OCR PDF/i });
    expect(pdfLinks[0]).toHaveAttribute('href', '/api/cases/1/exports/ocr-pdf?lang=zh');

    // Click Negotiation stage in 5-stage horizontal distribution bar
    await user.click(screen.getByTestId('stage-bar-Negotiation'));
    expect(screen.getByTestId('active-stage-filter')).toBeInTheDocument();
    expect(screen.getByText('2026-ER-002')).toBeInTheDocument();
    expect(screen.queryByText('2026-ER-001')).not.toBeInTheDocument();

    // Reset filter restores all 4 cases
    await user.click(screen.getByTestId('clear-stage-filter'));
    expect(screen.queryByTestId('active-stage-filter')).not.toBeInTheDocument();
    expect(screen.getByText('2026-ER-001')).toBeInTheDocument();
    expect(screen.getByText('2026-ER-004')).toBeInTheDocument();

    // Toggle to English
    await user.click(screen.getByRole('button', { name: /EN/i }));
    expect(screen.getByTestId('kpi-active-cases')).toHaveTextContent(/Active Cases/i);
    expect(screen.getByTestId('kpi-urgent-deadlines')).toHaveTextContent(/7-Day Urgent Deadlines/i);
    expect(screen.getByTestId('kpi-closed-this-year')).toHaveTextContent(/Closed This Year/i);
    expect(screen.getByTestId('kpi-total-severance')).toHaveTextContent(/Total Active Severance Exposure/i);

    const enPdfLinks = screen.getAllByRole('link', { name: /OCR PDF/i });
    expect(enPdfLinks[0]).toHaveAttribute('href', '/api/cases/1/exports/ocr-pdf?lang=en');
  });

  it('shows confirmation-guarded Reset Demo Data and Clear All Data for Editor and reloads dashboard', async () => {
    let dashboardState = SAMPLE_DASHBOARD;
    let clearCalled = 0;
    let resetCalled = 0;

    mockFetch({
      'GET /api/auth/me': () =>
        new Response(JSON.stringify({ username: 'hr', role: 'Editor' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        }),
      'GET /api/dashboard': () =>
        new Response(JSON.stringify(dashboardState), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        }),
      'POST /api/demo/clear': () => {
        clearCalled++;
        dashboardState = EMPTY_DASHBOARD;
        return new Response(JSON.stringify({ cleared: true }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      },
      'POST /api/demo/reset': () => {
        resetCalled++;
        dashboardState = SAMPLE_DASHBOARD;
        return new Response(JSON.stringify({ casesSeeded: 4, screenshotsSeeded: 3 }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      },
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    expect(await screen.findByText('2026-ER-001')).toBeInTheDocument();

    // Click Clear All Data -> opens confirmation modal -> confirm
    await user.click(screen.getByTestId('btn-clear-demo'));
    const modal = screen.getByRole('dialog');
    expect(modal).toBeInTheDocument();
    await user.click(within(modal).getByTestId('confirm-demo-action'));

    await waitFor(() => {
      expect(clearCalled).toBe(1);
      expect(screen.getByTestId('kpi-active-cases')).toHaveTextContent('0');
    });

    // Click Reset Demo Data -> opens confirmation modal -> confirm
    await user.click(screen.getByTestId('btn-reset-demo'));
    const resetModal = screen.getByRole('dialog');
    await user.click(within(resetModal).getByTestId('confirm-demo-action'));

    await waitFor(() => {
      expect(resetCalled).toBe(1);
      expect(screen.getByTestId('kpi-active-cases')).toHaveTextContent('3');
      expect(screen.getByText('2026-ER-001')).toBeInTheDocument();
    });
  });

  it('hides Reset Demo Data and Clear All Data controls for Viewer', async () => {
    mockFetch({
      'GET /api/auth/me': () =>
        new Response(JSON.stringify({ username: 'viewer', role: 'Viewer' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        }),
      'GET /api/dashboard': () =>
        new Response(JSON.stringify(SAMPLE_DASHBOARD), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        }),
    });

    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('kpi-active-cases')).toHaveTextContent('3');
    });
    expect(screen.queryByTestId('btn-reset-demo')).not.toBeInTheDocument();
    expect(screen.queryByTestId('btn-clear-demo')).not.toBeInTheDocument();
  });
});
