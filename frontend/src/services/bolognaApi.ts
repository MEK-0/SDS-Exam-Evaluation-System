// Bologna içe aktarma ve koordinatör hesabı API çağrılarını sunar.
import { apiClient } from './apiClient';
import type { ApiResponse, ApplyBolognaResult, BolognaPreview, CoordinatorAccountsResult, MissingCoordinator } from '../types/api';

export const BOLOGNA_FETCH_TIMEOUT_MS = 10 * 60 * 1000;

async function unwrap<T>(request: Promise<{ data: ApiResponse<T> }>): Promise<T> {
  const response = await request;
  if (!response.data.data) throw new Error(response.data.message ?? 'İşlem tamamlanamadı.');
  return response.data.data;
}

export const previewFromBologna = (departmentId: string) =>
  unwrap<BolognaPreview>(apiClient.post(`/bologna/departments/${departmentId}/preview/fetch`, undefined, { timeout: BOLOGNA_FETCH_TIMEOUT_MS }));

export function previewFromFile(departmentId: string, file: File): Promise<BolognaPreview> {
  const formData = new FormData();
  formData.append('file', file);
  return unwrap<BolognaPreview>(apiClient.post(`/bologna/departments/${departmentId}/preview/file`, formData, {
    headers: { 'Content-Type': 'multipart/form-data' },
  }));
}

export const applyBolognaPreview = (departmentId: string, input: { previewId: string; courseCodes: string[] }) =>
  unwrap<ApplyBolognaResult>(apiClient.post(`/bologna/departments/${departmentId}/apply`, input));

export async function downloadBolognaTemplate(): Promise<Blob> {
  const response = await apiClient.get<Blob>('/bologna/template', { responseType: 'blob' });
  return response.data;
}

export const getMissingCoordinators = (departmentId: string) =>
  unwrap<MissingCoordinator[]>(apiClient.get(`/catalog/departments/${departmentId}/coordinators/missing`));

export const createCoordinatorAccounts = (departmentId: string, usernames: string[]) =>
  unwrap<CoordinatorAccountsResult>(apiClient.post(`/catalog/departments/${departmentId}/coordinators/accounts`, { usernames }));
