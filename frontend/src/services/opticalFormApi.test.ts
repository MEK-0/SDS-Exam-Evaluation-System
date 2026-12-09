/* Boş optik form isteğinin uç noktasını ve parametrelerini doğrular. */
import { AxiosHeaders } from 'axios';
import type { AxiosAdapter } from 'axios';
import { afterEach, describe, expect, it } from 'vitest';
import { apiClient } from './apiClient';
import { downloadOpticalForm } from './opticalFormApi';

const originalAdapter = apiClient.defaults.adapter;

afterEach(() => {
  apiClient.defaults.adapter = originalAdapter;
});

describe('downloadOpticalForm', () => {
  it('IP6_RequestsExamEndpointWithQuestionCountAndBooklet', async () => {
    const seen: { url?: string; params?: Record<string, unknown> }[] = [];
    const adapter: AxiosAdapter = config => {
      seen.push({ url: config.url, params: config.params });
      return Promise.resolve({ data: new Blob(['x']), status: 200, statusText: 'OK', headers: new AxiosHeaders(), config });
    };
    apiClient.defaults.adapter = adapter;
    const file = await downloadOpticalForm({ examId: 'e1', questionCount: 25, booklet: false });
    expect(seen).toEqual([{ url: '/exams/e1/optical-form', params: { questionCount: 25, booklet: false } }]);
    expect(file.fileName).toBe('bos-optik-form.pdf');
  });
});
