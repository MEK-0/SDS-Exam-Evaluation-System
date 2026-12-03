// API istemcisinin hata mesajını ve satır bazlı hata listesini koruduğunu doğrular.
import { AxiosError, type AxiosAdapter } from 'axios';
import { describe, expect, it } from 'vitest';
import { apiClient } from './apiClient';
import { ApiError } from './apiError';

const failing: AxiosAdapter = config => Promise.reject(new AxiosError('Request failed', 'ERR_BAD_REQUEST', config, null, {
  data: { success: false, data: null, message: 'Dosya okunamadı.', errors: ['Satır 3: ders kodu boş.'] },
  status: 400,
  statusText: 'Bad Request',
  headers: {},
  config,
}));

describe('apiClient', () => {
  it('Y2_10_ErrorResponseKeepsRowErrors', async () => {
    const error: unknown = await apiClient.get('/x', { adapter: failing }).catch((reason: unknown) => reason);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).message).toBe('Dosya okunamadı.');
    expect((error as ApiError).errors).toEqual(['Satır 3: ders kodu boş.']);
  });
});
