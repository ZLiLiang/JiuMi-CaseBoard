import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { CaseDetail, EvidenceFile } from './api/cases';

vi.mock('mammoth', () => ({
  default: {
    convertToHtml: vi.fn(async () => ({
      value: '<p>Rendered DOCX Preview Content</p>',
      messages: [],
    })),
  },
}));

const sampleEvidence: EvidenceFile[] = [
  {
    id: 10,
    caseId: 1,
    originalFileName: 'contract_memo.docx',
    storageRelativePath: '2026-ER-001/abc.docx',
    sha256Hash: 'a1b2c3d4e5f60718293a4b5c6d7e8f90a1b2c3d4e5f60718293a4b5c6d7e8f90',
    fileSize: 2048,
    contentType: 'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
    isChatScreenshot: false,
    ocrStatus: 'None',
    ocrError: null,
    sortOrder: 1,
    isArchived: false,
    uploadedAt: '2026-12-20T08:00:00Z',
  },
  {
    id: 11,
    caseId: 1,
    originalFileName: 'wechat_01.png',
    storageRelativePath: '2026-ER-001/def.png',
    sha256Hash: 'f0e1d2c3b4a5968778695a4b3c2d1e0ff0e1d2c3b4a5968778695a4b3c2d1e0f',
    fileSize: 4096,
    contentType: 'image/png',
    isChatScreenshot: true,
    ocrStatus: 'Pending',
    ocrError: null,
    sortOrder: 2,
    isArchived: false,
    uploadedAt: '2026-12-20T08:01:00Z',
  },
];

function futureDateStr(daysFromNow: number): string {
  const d = new Date(Date.now() + daysFromNow * 86400 * 1000);
  return d.toISOString().slice(0, 10);
}

const sampleCaseDetail: CaseDetail = {
  id: 1,
  caseNo: '2026-ER-001',
  employeeName: 'Zhang Wei',
  employeeCode: 'EMP-001',
  tenureYears: 3.5,
  department: 'R&D',
  category: 'MutualSeparation',
  stage: 'Investigation',
  keyDeadline: futureDateStr(3),
  estimatedSeverance: 45000,
  severanceSnapshotJson: null,
  summary: 'Mutual separation discussion in progress.',
  createdAt: '2026-12-18T08:00:00Z',
  updatedAt: '2026-12-20T08:00:00Z',
  timelineEvents: [
    {
      id: 100,
      caseId: 1,
      eventDate: '2026-12-19',
      description: 'First HR interview completed',
      linkedEvidenceId: 10,
      linkedEvidenceFileName: 'contract_memo.docx',
      isUrgent: false,
      createdAt: '2026-12-19T09:00:00Z',
    },
  ],
  evidenceFiles: sampleEvidence,
};

function jsonResponse(data: unknown, status = 200) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

describe('Case Intake, Workspace, Timeline & Evidence Archive Flows', () => {
  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('Editor creates a new case with attached files and navigates to Case Workspace', async () => {
    const uploadedCalls: { isChat: string; fileNames: string[] }[] = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (method === 'GET' && url === '/api/auth/me') {
        return jsonResponse({ username: 'hr', role: 'Editor' });
      }
      if (method === 'POST' && url === '/api/cases') {
        const body = JSON.parse(String(init?.body ?? '{}'));
        expect(body.employeeName).toBe('Li Ming');
        expect(body.category).toBe('MutualSeparation');
        return jsonResponse({ ...sampleCaseDetail, id: 1, employeeName: 'Li Ming' }, 201);
      }
      if (method === 'POST' && url === '/api/cases/1/evidence') {
        const fd = init?.body as FormData;
        const files = fd.getAll('files').map((f) => (f as File).name);
        const isChat = String(fd.get('isChatScreenshot'));
        uploadedCalls.push({ isChat, fileNames: files });
        return jsonResponse([], 201);
      }
      if (method === 'GET' && url === '/api/cases/1') {
        return jsonResponse({ ...sampleCaseDetail, employeeName: 'Li Ming' });
      }
      if (method === 'GET' && url === '/api/severance/config') {
        return jsonResponse({
          id: 1,
          localThreeTimesAvgWageCap: 36000,
          defaultRoundingRule: 'StatutoryHalfYear',
          defaultApplyWageCap: true,
          defaultApplyTwelveYearCap: true,
          defaultApplyNoticePayCap: false,
          updatedAt: '2026-12-20T08:00:00Z',
        });
      }
      throw new Error(`Unexpected fetch: ${method} ${url}`);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/cases/new']}>
        <App />
      </MemoryRouter>,
    );

    const nameInput = await screen.findByLabelText(/员工姓名/i);
    await user.type(nameInput, 'Li Ming');
    await user.type(screen.getByLabelText(/工号/i), 'EMP-088');
    await user.type(screen.getByLabelText(/部门/i), 'Engineering');

    const generalInput = screen.getByTestId('intake-general-files') as HTMLInputElement;
    const pdfFile = new File(['%PDF-1.4'], 'offer.pdf', { type: 'application/pdf' });
    await user.upload(generalInput, pdfFile);

    const chatInput = screen.getByTestId('intake-chat-files') as HTMLInputElement;
    const pngFile = new File(['pngdata'], 'chat1.png', { type: 'image/png' });
    await user.upload(chatInput, pngFile);

    await user.click(screen.getByRole('button', { name: /创建并保存案件/i }));

    expect(await screen.findByText('2026-ER-001')).toBeInTheDocument();
    expect(uploadedCalls).toEqual(
      expect.arrayContaining([
        { isChat: 'false', fileNames: ['offer.pdf'] },
        { isChat: 'true', fileNames: ['chat1.png'] },
      ]),
    );
  });

  it('Editor switches stages, manages timeline, previews DOCX via mammoth, and soft-archives evidence', async () => {
    let currentCase = structuredClone(sampleCaseDetail);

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
        return jsonResponse({
          id: 1,
          localThreeTimesAvgWageCap: 36000,
          defaultRoundingRule: 'StatutoryHalfYear',
          defaultApplyWageCap: true,
          defaultApplyTwelveYearCap: true,
          defaultApplyNoticePayCap: false,
          updatedAt: '2026-12-20T08:00:00Z',
        });
      }
      if (method === 'PATCH' && url === '/api/cases/1/stage') {
        const body = JSON.parse(String(init?.body ?? '{}'));
        currentCase = { ...currentCase, stage: body.stage };
        return jsonResponse(currentCase);
      }
      if (method === 'POST' && url === '/api/cases/1/timeline') {
        const body = JSON.parse(String(init?.body ?? '{}'));
        const newEvent = {
          id: 101,
          caseId: 1,
          eventDate: body.eventDate,
          description: body.description,
          linkedEvidenceId: body.linkedEvidenceId ?? null,
          linkedEvidenceFileName: body.linkedEvidenceId === 10 ? 'contract_memo.docx' : null,
          isUrgent: Boolean(body.isUrgent),
          createdAt: '2026-12-21T08:00:00Z',
        };
        currentCase = { ...currentCase, timelineEvents: [...currentCase.timelineEvents, newEvent] };
        return jsonResponse(newEvent, 201);
      }
      if (method === 'DELETE' && url === '/api/cases/1/timeline/101') {
        currentCase = {
          ...currentCase,
          timelineEvents: currentCase.timelineEvents.filter((e) => e.id !== 101),
        };
        return new Response(null, { status: 204 });
      }
      if (method === 'GET' && url === '/api/cases/1/evidence/10/content') {
        return new Response(new Uint8Array([80, 75, 3, 4]), {
          status: 200,
          headers: { 'Content-Type': 'application/vnd.openxmlformats-officedocument.wordprocessingml.document' },
        });
      }
      if (method === 'DELETE' && url === '/api/cases/1/evidence/11') {
        currentCase = {
          ...currentCase,
          evidenceFiles: currentCase.evidenceFiles.filter((e) => e.id !== 11),
        };
        return jsonResponse({ id: 11, isArchived: true });
      }
      throw new Error(`Unexpected fetch: ${method} ${url}`);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/cases/1']}>
        <App />
      </MemoryRouter>,
    );

    // Header shows CaseNo and 7-day urgent deadline badge
    expect(await screen.findByText('2026-ER-001')).toBeInTheDocument();
    expect(screen.getByTestId('urgent-deadline-badge')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: /OCR 工作台/i })).toHaveAttribute('href', '/cases/1/ocr');
    expect(screen.getByTestId('export-zip-slot')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/bundle.zip?lang=zh',
    );

    // Switch stage to Negotiation
    await user.click(screen.getByRole('button', { name: /协商谈判/i }));
    await waitFor(() => {
      expect(screen.getByRole('button', { name: /协商谈判/i })).toHaveAttribute('aria-pressed', 'true');
    });

    // Add timeline event linked to evidence
    await user.click(screen.getByRole('button', { name: /添加节点/i }));
    await user.type(screen.getByLabelText(/事件描述/i), 'Sent draft settlement offer');
    await user.selectOptions(screen.getByLabelText(/关联证据/i), '10');
    await user.click(screen.getByRole('button', { name: /保存节点/i }));

    expect(await screen.findByText('Sent draft settlement offer')).toBeInTheDocument();

    // Preview DOCX via mammoth
    const docxRow = screen.getByTestId('evidence-row-10');
    await user.click(within(docxRow).getByRole('button', { name: /预览/i }));
    expect(await screen.findByText('Rendered DOCX Preview Content')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /关闭/i }));

    // Soft-archive chat screenshot
    const pngRow = screen.getByTestId('evidence-row-11');
    await user.click(within(pngRow).getByRole('button', { name: /归档移除/i }));
    await waitFor(() => {
      expect(screen.queryByTestId('evidence-row-11')).not.toBeInTheDocument();
    });
  });

  it('Viewer has read-only Case Workspace with write controls hidden and supports zh/en toggle', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (method === 'GET' && url === '/api/auth/me') {
        return jsonResponse({ username: 'viewer', role: 'Viewer' });
      }
      if (method === 'GET' && url === '/api/cases/1') {
        return jsonResponse(sampleCaseDetail);
      }
      if (method === 'GET' && url === '/api/severance/config') {
        return jsonResponse({
          id: 1,
          localThreeTimesAvgWageCap: 36000,
          defaultRoundingRule: 'StatutoryHalfYear',
          defaultApplyWageCap: true,
          defaultApplyTwelveYearCap: true,
          defaultApplyNoticePayCap: false,
          updatedAt: '2026-12-20T08:00:00Z',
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

    expect(await screen.findByText('2026-ER-001')).toBeInTheDocument();
    const docxRow = screen.getByTestId('evidence-row-10');
    expect(within(docxRow).getByText('contract_memo.docx')).toBeInTheDocument();

    // Write controls are hidden for Viewer
    expect(screen.queryByRole('button', { name: /添加节点/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /归档移除/i })).not.toBeInTheDocument();
    expect(screen.queryByTestId('workspace-upload-input')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /协商谈判/i })).not.toBeInTheDocument();

    // Preview, Download, and Full-Case ZIP Export are available for Viewer
    expect(within(docxRow).getByRole('button', { name: /预览/i })).toBeInTheDocument();
    expect(within(docxRow).getByRole('link', { name: /下载/i })).toBeInTheDocument();
    expect(screen.getByTestId('export-zip-slot')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/bundle.zip?lang=zh',
    );

    // Switch to English
    await user.click(screen.getByRole('button', { name: /EN/i }));
    expect(screen.getByText(/Immutable Evidence Archive/i)).toBeInTheDocument();
    expect(screen.getByText(/Investigation/i)).toBeInTheDocument();
    expect(screen.getByTestId('export-zip-slot')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/bundle.zip?lang=en',
    );
  });
});
