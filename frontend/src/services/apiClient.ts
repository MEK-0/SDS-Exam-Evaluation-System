/* SDS backend çağrıları için Axios istemcisini yapılandırır. */
import axios from 'axios';
import { ApiError } from './apiError';
import { authStore } from './authStore';

export const apiClient = axios.create({ baseURL: import.meta.env.VITE_API_BASE_URL ?? 'http://localhost:5000/api', headers: { 'Content-Type': 'application/json' } });
apiClient.interceptors.request.use((config) => { const token = authStore.getToken(); if (token) config.headers.Authorization = `Bearer ${token}`; return config; });
apiClient.interceptors.response.use((response) => response, async (error: unknown) => { if (!axios.isAxiosError(error)) return Promise.reject(error); if (error.response?.status === 401) authStore.clear(); const responseData = await readErrorBody(error.response?.data); const message = typeof responseData === 'object' && responseData !== null && 'message' in responseData && typeof responseData.message === 'string' ? responseData.message : error.message; const errors = typeof responseData === 'object' && responseData !== null && 'errors' in responseData && Array.isArray(responseData.errors) ? responseData.errors.filter((item: unknown): item is string => typeof item === 'string') : []; const data = typeof responseData === 'object' && responseData !== null && 'data' in responseData ? responseData.data : null; return Promise.reject(new ApiError(message, errors, error.response?.status ?? null, data)); });

async function readErrorBody(body: unknown): Promise<unknown> {
  if (!(body instanceof Blob)) return body;
  try {
    const parsed: unknown = JSON.parse(await body.text());
    return parsed;
  } catch {
    return null;
  }
}
