import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { App } from './App';
import type { OcrWorkbenchData } from './api/ocr';

function jsonResponse(data: unknown, status = 200) {
  return new Response(JSON.stringify(data), {
    status,
    headers: { 'Content-Type': 'application/json' },
  });
}

function makeInitialWorkbench(): OcrWorkbenchData {
  return {
    caseId: 1,
    caseNo: '2026-ER-001',
    employeeName: '张伟',
    screenshots: [
      {
        id: 101,
        caseId: 1,
        originalFileName: 'wechat_01.png',
        storageRelativePath: '2026-ER-001/shot1.png',
        sha256Hash: 'aaa111',
        fileSize: 4096,
        contentType: 'image/png',
        isChatScreenshot: true,
        ocrStatus: 'Completed',
        ocrError: null,
        sortOrder: 1,
        isArchived: false,
        uploadedAt: '2026-12-20T08:00:00Z',
      },
      {
        id: 102,
        caseId: 1,
        originalFileName: 'wechat_02.png',
        storageRelativePath: '2026-ER-001/shot2.png',
        sha256Hash: 'bbb222',
        fileSize: 5120,
        contentType: 'image/png',
        isChatScreenshot: true,
        ocrStatus: 'Completed',
        ocrError: null,
        sortOrder: 2,
        isArchived: false,
        uploadedAt: '2026-12-20T08:05:00Z',
      },
    ],
    messages: [
      {
        id: 201,
        caseId: 1,
        evidenceFileId: 101,
        sequenceNo: 1,
        speakerRole: 'Timestamp',
        messageTimeText: '昨天 14:30',
        textContent: '昨天 14:30',
        confidence: 0.99,
        bboxJson: '{"x":0.35,"y":0.12,"w":0.30,"h":0.03}',
        isHumanEdited: false,
      },
      {
        id: 202,
        caseId: 1,
        evidenceFileId: 101,
        sequenceNo: 2,
        speakerRole: 'Employee',
        messageTimeText: null,
        textContent: '您好，关于赔偿方案我想再确认一下。',
        confidence: 0.95,
        bboxJson: '{"x":0.14,"y":0.22,"w":0.52,"h":0.06}',
        isHumanEdited: false,
      },
      {
        id: 203,
        caseId: 1,
        evidenceFileId: 102,
        sequenceNo: 1,
        speakerRole: 'HR',
        messageTimeText: null,
        textContent: '好的，赔偿方案明细已发送到您邮箱。',
        confidence: 0.97,
        bboxJson: '{"x":0.36,"y":0.30,"w":0.50,"h":0.06}',
        isHumanEdited: true,
      },
    ],
  };
}

describe('Offline Chat Screenshot OCR Workbench', () => {
  afterEach(() => {
    vi.restoreAllMocks();
    localStorage.clear();
  });

  it('Editor views three panes, syncs red bbox on card click, searches with yellow marks, edits/deletes/adds messages, and force-reruns', async () => {
    let workbench = makeInitialWorkbench();
    const rerunCalls: Array<{ evidenceId: number; forceOverwrite: boolean }> = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();

      if (url.endsWith('/api/auth/me')) {
        return jsonResponse({ username: 'hr', role: 'Editor' });
      }
      if (url.endsWith('/api/cases/1/ocr/workbench') && method === 'GET') {
        return jsonResponse(workbench);
      }
      if (url.endsWith('/api/cases/1/ocr/messages/202') && method === 'PUT') {
        const body = JSON.parse(String(init?.body)) as { textContent: string; speakerRole: 'HR' | 'Employee' | 'Timestamp' | 'System'; messageTimeText: string | null };
        const updated = {
          ...workbench.messages.find((m) => m.id === 202)!,
          textContent: body.textContent,
          speakerRole: body.speakerRole,
          messageTimeText: body.messageTimeText,
          isHumanEdited: true,
        };
        workbench = {
          ...workbench,
          messages: workbench.messages.map((m) => (m.id === 202 ? updated : m)),
        };
        return jsonResponse(updated);
      }
      if (url.endsWith('/api/cases/1/ocr/messages/201') && method === 'DELETE') {
        workbench = {
          ...workbench,
          messages: workbench.messages.filter((m) => m.id !== 201),
        };
        return jsonResponse({ id: 201, isDeleted: true });
      }
      if (url.endsWith('/api/cases/1/ocr/messages') && method === 'POST') {
        const body = JSON.parse(String(init?.body)) as { evidenceFileId: number; speakerRole: 'HR' | 'Employee' | 'Timestamp' | 'System'; textContent: string };
        const created = {
          id: 299,
          caseId: 1,
          evidenceFileId: body.evidenceFileId,
          sequenceNo: 99,
          speakerRole: body.speakerRole,
          messageTimeText: null,
          textContent: body.textContent,
          confidence: 1,
          bboxJson: '{"x":0,"y":0,"w":0,"h":0}',
          isHumanEdited: true,
        };
        workbench = {
          ...workbench,
          messages: [...workbench.messages, created],
        };
        return jsonResponse(created, 201);
      }
      if (url.includes('/api/cases/1/ocr/screenshots/') && url.endsWith('/rerun') && method === 'POST') {
        const match = url.match(/screenshots\/(\d+)\/rerun/);
        const evidenceId = Number(match?.[1] ?? 0);
        const body = JSON.parse(String(init?.body ?? '{}')) as { forceOverwrite?: boolean };
        rerunCalls.push({ evidenceId, forceOverwrite: Boolean(body.forceOverwrite) });
        return jsonResponse({ evidenceId, ocrStatus: 'Pending', forceOverwrite: Boolean(body.forceOverwrite) }, 202);
      }

      return jsonResponse({}, 404);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/cases/1/ocr']}>
        <App />
      </MemoryRouter>,
    );

    // Wait for workbench to load
    await waitFor(() => {
      expect(screen.getByTestId('ocr-shot-item-101')).toHaveTextContent('wechat_01.png');
      expect(screen.getByTestId('ocr-shot-item-102')).toHaveTextContent('wechat_02.png');
    });

    // Center pane initially shows first screenshot
    const previewImg = screen.getByTestId('ocr-preview-image') as HTMLImageElement;
    expect(previewImg.getAttribute('src')).toContain('/api/cases/1/evidence/101/content');

    // Export PDF and Word buttons are wired with active language
    expect(screen.getByTestId('ocr-export-pdf-btn')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/ocr-pdf?lang=zh',
    );
    expect(screen.getByTestId('ocr-export-docx-btn')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/ocr-docx?lang=zh',
    );

    // Click dialogue card #203 (which belongs to screenshot 102) -> switches active screenshot & highlights red bbox
    const card203 = screen.getByTestId('ocr-message-card-203');
    await user.click(card203);

    await waitFor(() => {
      expect(previewImg.getAttribute('src')).toContain('/api/cases/1/evidence/102/content');
    });
    const activeBbox = screen.getByTestId('ocr-bbox-203');
    expect(activeBbox).toHaveAttribute('data-active', 'true');

    // Full-text keyword search across all screenshots with yellow <mark> and total hit count
    const searchInput = screen.getByTestId('ocr-search-input');
    await user.type(searchInput, '赔偿方案');

    await waitFor(() => {
      const hitBadge = screen.getByTestId('ocr-search-hits');
      expect(hitBadge).toHaveTextContent('2');
      const marks = document.querySelectorAll('mark');
      expect(marks.length).toBe(2);
    });

    await user.clear(searchInput);

    // Inline edit message 202
    const card202 = screen.getByTestId('ocr-message-card-202');
    await user.click(within(card202).getByTestId('ocr-edit-btn-202'));
    const editTextarea = screen.getByTestId('ocr-edit-text-202');
    await user.clear(editTextarea);
    await user.type(editTextarea, '已人工修正的赔偿确认记录');
    await user.selectOptions(screen.getByTestId('ocr-edit-speaker-202'), 'HR');
    await user.click(screen.getByTestId('ocr-save-edit-202'));

    await waitFor(() => {
      expect(screen.getByText('已人工修正的赔偿确认记录')).toBeInTheDocument();
    });

    // Delete noise message 201
    await user.click(screen.getByTestId('ocr-delete-btn-201'));
    await waitFor(() => {
      expect(screen.queryByTestId('ocr-message-card-201')).not.toBeInTheDocument();
    });

    // Manually add a missed message
    await user.click(screen.getByTestId('ocr-add-message-toggle'));
    await user.type(screen.getByTestId('ocr-add-message-text'), '人工补录遗漏消息');
    await user.click(screen.getByTestId('ocr-add-message-submit'));

    await waitFor(() => {
      expect(screen.getByText('人工补录遗漏消息')).toBeInTheDocument();
    });

    // Force-overwrite re-run requires explicit secondary confirmation dialog
    await user.click(screen.getByTestId('ocr-force-rerun-btn-102'));
    expect(screen.getByTestId('ocr-force-confirm-modal')).toBeInTheDocument();
    await user.click(screen.getByTestId('ocr-force-confirm-submit'));

    await waitFor(() => {
      expect(rerunCalls).toContainEqual({ evidenceId: 102, forceOverwrite: true });
    });
  });

  it('Viewer can browse, search, and click-to-highlight bboxes while all write controls are hidden', async () => {
    const workbench = makeInitialWorkbench();

    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
      if (url.endsWith('/api/auth/me')) {
        return jsonResponse({ username: 'viewer', role: 'Viewer' });
      }
      if (url.endsWith('/api/cases/1/ocr/workbench')) {
        return jsonResponse(workbench);
      }
      return jsonResponse({}, 404);
    });

    const user = userEvent.setup();
    render(
      <MemoryRouter initialEntries={['/cases/1/ocr']}>
        <App />
      </MemoryRouter>,
    );

    await waitFor(() => {
      expect(screen.getByTestId('ocr-shot-item-101')).toHaveTextContent('wechat_01.png');
    });

    // Viewer can search and click-to-highlight
    await user.type(screen.getByTestId('ocr-search-input'), '赔偿方案');
    expect(screen.getByTestId('ocr-search-hits')).toHaveTextContent('2');

    await user.click(screen.getByTestId('ocr-message-card-203'));
    expect(screen.getByTestId('ocr-bbox-203')).toHaveAttribute('data-active', 'true');

    // All write controls are hidden for Viewer
    expect(screen.queryByTestId('ocr-upload-dropzone')).not.toBeInTheDocument();
    expect(screen.queryByTestId('ocr-edit-btn-202')).not.toBeInTheDocument();
    expect(screen.queryByTestId('ocr-delete-btn-201')).not.toBeInTheDocument();
    expect(screen.queryByTestId('ocr-add-message-toggle')).not.toBeInTheDocument();
    expect(screen.queryByTestId('ocr-rerun-btn-101')).not.toBeInTheDocument();
    expect(screen.queryByTestId('ocr-force-rerun-btn-101')).not.toBeInTheDocument();

    // Viewer can export PDF and Word with active language (zh -> en)
    expect(screen.getByTestId('ocr-export-pdf-btn')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/ocr-pdf?lang=zh',
    );
    expect(screen.getByTestId('ocr-export-docx-btn')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/ocr-docx?lang=zh',
    );

    await user.click(screen.getByRole('button', { name: /EN/i }));
    expect(screen.getByTestId('ocr-export-pdf-btn')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/ocr-pdf?lang=en',
    );
    expect(screen.getByTestId('ocr-export-docx-btn')).toHaveAttribute(
      'href',
      '/api/cases/1/exports/ocr-docx?lang=en',
    );
  });
});
