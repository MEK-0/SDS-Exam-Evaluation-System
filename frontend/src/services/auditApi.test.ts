/* Denetim kaydı PDF dışa aktarımının uç noktasını, filtre parametrelerini ve dosya adını doğrular. */
import { AxiosHeaders } from 'axios';
import type { AxiosAdapter } from 'axios';
import { afterEach, describe, expect, it } from 'vitest';
import { apiClient } from './apiClient';
import { auditExportFileName, exportAuditEntries } from './auditApi';

const originalAdapter = apiClient.defaults.adapter;

afterEach(() => {
  apiClient.defaults.adapter = originalAdapter;
});

describe('exportAuditEntries', () => {
  it('R_AuditPdf_5_RequestsPdfWithFiltersAndNoPaging', async () => {
    const seen: { url?: string; params?: Record<string, string> }[] = [];
    const adapter: AxiosAdapter = config => {
      seen.push({ url: config.url, params: config.params });
      return Promise.resolve({ data: new Blob(['x']), status: 200, statusText: 'OK', headers: new AxiosHeaders(), config });
    };
    apiClient.defaults.adapter = adapter;
    const file = await exportAuditEntries({ from: '2026-12-01T00:00:00.000Z', action: 'GradeAdjusted', courseId: 'c1' });
    expect(seen).toEqual([{ url: '/admin/audit-entries/export', params: { from: '2026-12-01T00:00:00.000Z', action: 'GradeAdjusted', courseId: 'c1', format: 'pdf' } }]);
    expect(file.fileName).toMatch(/^islem-kayitlari-\d{8}\.pdf$/);
  });

  it('R_AuditPdf_5_FileNameUsesYearMonthDay', () => {
    expect(auditExportFileName(new Date(2026, 11, 9))).toBe('islem-kayitlari-20261209.pdf');
  });
});
