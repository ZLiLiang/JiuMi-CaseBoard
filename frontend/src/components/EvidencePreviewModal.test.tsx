import { describe, expect, it, vi } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import { I18nProvider } from '../i18n/I18nContext';
import { EvidencePreviewModal, sanitizeMammothHtml } from './EvidencePreviewModal';

vi.mock('mammoth', () => ({
  default: {
    convertToHtml: vi.fn().mockResolvedValue({
      value:
        '<p>Safe Contract Clause</p>' +
        '<script>window.__xss = true;</script>' +
        '<a href="javascript:alert(1)">Malicious Link</a>' +
        '<img src="x" onerror="window.__xssImg = true" />',
    }),
  },
}));

describe('EvidencePreviewModal XSS sanitization', () => {
  it('strips <script>, javascript: links, and inline event handlers via DOMPurify', () => {
    const clean = sanitizeMammothHtml(
      '<p>Hello</p><script>alert(1)</script><a href="javascript:alert(2)">bad</a><svg onload="alert(3)"></svg>',
    );
    expect(clean).toContain('<p>Hello</p>');
    expect(clean).not.toContain('<script');
    expect(clean).not.toContain('javascript:');
    expect(clean).not.toContain('onload');
  });

  it('renders sanitized DOCX HTML without scripts or javascript: hrefs', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(new Uint8Array([0x50, 0x4b, 0x03, 0x04]), { status: 200 }),
    );

    const { container } = render(
      <I18nProvider>
        <EvidencePreviewModal
          caseId={1}
          evidence={{
            id: 10,
            caseId: 1,
            originalFileName: 'contract.docx',
            storageRelativePath: '2026-ER-001/contract.docx',
            sha256Hash: 'a'.repeat(64),
            fileSize: 2048,
            contentType:
              'application/vnd.openxmlformats-officedocument.wordprocessingml.document',
            isChatScreenshot: false,
            ocrStatus: 'None',
            ocrError: null,
            sortOrder: 1,
            isArchived: false,
            uploadedAt: '2026-12-24T00:00:00Z',
          }}
          onClose={() => {}}
        />
      </I18nProvider>,
    );

    await waitFor(() => {
      expect(screen.getByText('Safe Contract Clause')).toBeInTheDocument();
    });

    expect(container.querySelector('script')).toBeNull();
    const maliciousLink = screen.getByText('Malicious Link');
    expect(maliciousLink.tagName).toBe('A');
    expect(maliciousLink.getAttribute('href')).toBeNull();
    const img = container.querySelector('img');
    expect(img?.getAttribute('onerror')).toBeNull();

    fetchSpy.mockRestore();
  });
});
