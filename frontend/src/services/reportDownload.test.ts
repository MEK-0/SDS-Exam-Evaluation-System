// Rapor indirmede dosya adının başlıktan okunmasını ve blob hata gövdesindeki mesajın korunmasını sınar.
import { AxiosError, AxiosHeaders, type AxiosAdapter } from 'axios';
import { afterEach, describe, expect, it } from 'vitest';
import { apiClient } from './apiClient';
import { downloadReport } from './examApi';

const originalAdapter = apiClient.defaults.adapter;

function succeeding(headers: Record<string, string>, requested: string[]): AxiosAdapter {
  return config => {
    requested.push(`${config.url}?format=${String(config.params.format)}`);
    return Promise.resolve({ data: new Blob(['x']), status: 200, statusText: 'OK', headers, config });
  };
}

function failing(body: string, status: number): AxiosAdapter {
  return config => Promise.reject(new AxiosError('Request failed with status code ' + status, 'ERR_BAD_REQUEST', config, null, {
    data: new Blob([body]),
    status,
    statusText: 'Error',
    headers: new AxiosHeaders(),
    config,
  }));
}

afterEach(() => {
  apiClient.defaults.adapter = originalAdapter;
});

describe('downloadReport', () => {
  it('Y5_31_UsesServerFileName', async () => {
    const requested: string[] = [];
    apiClient.defaults.adapter = succeeding({ 'content-disposition': "attachment; filename=blm101-vize.pdf; filename*=UTF-8''blm101-vize.pdf" }, requested);
    const file = await downloadReport('analysis', 'e1', 'pdf');
    expect(file.fileName).toBe('blm101-vize.pdf');
    expect(requested).toEqual(['/exams/e1/analysis/export?format=pdf']);
  });

  it('Y5_31_FallsBackWhenHeaderIsNotExposed', async () => {
    const requested: string[] = [];
    apiClient.defaults.adapter = succeeding({}, requested);
    expect((await downloadReport('grades', 'e1', 'xlsx')).fileName).toBe('not-listesi.xlsx');
    expect((await downloadReport('term', 'c1', 'docx')).fileName).toBe('donem-degerlendirme.docx');
    expect(requested).toEqual(['/exams/e1/grades/export?format=xlsx', '/courses/c1/term-analysis/export?format=docx']);
  });

  it('Y5_31_ShowsTurkishMessageFromBlobErrorBody', async () => {
    apiClient.defaults.adapter = failing(JSON.stringify({ success: false, data: null, message: 'Sınav bulunamadı veya erişim yetkiniz yok.', errors: null }), 404);
    await expect(downloadReport('analysis', 'e1', 'pdf')).rejects.toThrow('Sınav bulunamadı veya erişim yetkiniz yok.');
  });

  it('Y5_31_UsesTurkishFallbackWhenBodyHasNoMessage', async () => {
    apiClient.defaults.adapter = failing('', 500);
    await expect(downloadReport('analysis', 'e1', 'pdf')).rejects.toThrow('Dosya indirilemedi.');
  });

  it('Y5_20_SendsReportParamsWithFormat', async () => {
    const requested: Array<{ url: string | undefined; params: unknown }> = [];
    apiClient.defaults.adapter = config => {
      requested.push({ url: config.url, params: config.params });
      return Promise.resolve({ data: new Blob(['x']), status: 200, statusText: 'OK', headers: {}, config });
    };
    await downloadReport('student', 'c1', 'pdf', { studentNumber: '2001', anonymous: false });
    await downloadReport('department', 'd1', 'xlsx', { termId: 't1' });
    await downloadReport('courseFile', 'c1', 'docx', { anonymous: true });
    expect(requested).toEqual([
      { url: '/courses/c1/reports/student/export', params: { format: 'pdf', studentNumber: '2001', anonymous: false } },
      { url: '/reports/departments/d1/export', params: { format: 'xlsx', termId: 't1' } },
      { url: '/courses/c1/course-file/export', params: { format: 'docx', anonymous: true } },
    ]);
  });
});
