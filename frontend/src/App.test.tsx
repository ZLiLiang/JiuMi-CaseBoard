import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';

function mockFetchSequence(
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

describe('JiuMi-CaseBoard Walking Skeleton', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('shows login page in zh by default and toggles to en in one click without reload', async () => {
    mockFetchSequence({
      'GET /api/auth/me': () => new Response(null, { status: 401 }),
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    expect(await screen.findByRole('heading', { name: /登录系统/i })).toBeInTheDocument();

    const langToggle = screen.getByRole('button', { name: /EN/i });
    await user.click(langToggle);

    expect(screen.getByRole('heading', { name: /Sign In/i })).toBeInTheDocument();
  });

  it('autofills Editor (hr) credentials, logs in, and shows write navigation items', async () => {
    mockFetchSequence({
      'GET /api/auth/me': () => new Response(null, { status: 401 }),
      'POST /api/auth/login': async (init) => {
        const body = JSON.parse(String(init?.body ?? '{}'));
        expect(body).toEqual({ username: 'hr', password: 'hr123' });
        return new Response(JSON.stringify({ username: 'hr', role: 'Editor' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      },
      'GET /api/dashboard': () =>
        new Response(
          JSON.stringify({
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
          }),
          {
            status: 200,
            headers: { 'Content-Type': 'application/json' },
          },
        ),
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/']}>
        <App />
      </MemoryRouter>,
    );

    const hrAutofill = await screen.findByRole('button', { name: /hr.*Editor/i });
    await user.click(hrAutofill);

    expect(screen.getByLabelText(/用户名/i)).toHaveValue('hr');
    expect(screen.getByLabelText(/密码/i)).toHaveValue('hr123');

    await user.click(screen.getByRole('button', { name: /^登录$/i }));

    expect(await screen.findByRole('link', { name: /案件总览/i })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /新建案件录入/i })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /赔偿计算器/i })).toBeInTheDocument();
  });

  it('autofills Viewer credentials, hides write navigation items, supports bilingual toggle and logout', async () => {
    mockFetchSequence({
      'GET /api/auth/me': () => new Response(null, { status: 401 }),
      'POST /api/auth/login': async (init) => {
        const body = JSON.parse(String(init?.body ?? '{}'));
        expect(body).toEqual({ username: 'viewer', password: 'viewer123' });
        return new Response(JSON.stringify({ username: 'viewer', role: 'Viewer' }), {
          status: 200,
          headers: { 'Content-Type': 'application/json' },
        });
      },
      'GET /api/dashboard': () =>
        new Response(
          JSON.stringify({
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
          }),
          {
            status: 200,
            headers: { 'Content-Type': 'application/json' },
          },
        ),
      'POST /api/auth/logout': () =>
        new Response(JSON.stringify({ loggedOut: true }), {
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

    const viewerAutofill = await screen.findByRole('button', { name: /viewer.*Viewer/i });
    await user.click(viewerAutofill);
    await user.click(screen.getByRole('button', { name: /^登录$/i }));

    expect(await screen.findByRole('link', { name: /案件总览/i })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /新建案件/i })).not.toBeInTheDocument();
    expect(screen.getByText(/只读查看/i)).toBeInTheDocument();

    // Switch language inside authenticated shell
    await user.click(screen.getByRole('button', { name: /EN/i }));
    expect(screen.getByRole('link', { name: /Overview Dashboard/i })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: /New Case Intake/i })).not.toBeInTheDocument();

    // Logout returns to login screen
    await user.click(screen.getByRole('button', { name: /Sign Out/i }));
    await waitFor(() => {
      expect(screen.getByRole('heading', { name: /Sign In/i })).toBeInTheDocument();
    });
  });
});
