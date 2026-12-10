// Sistem Yöneticisi için hesap, dekan ataması ve teknik ayar API çağrılarını sunar.
import { apiClient } from './apiClient';
import type { AiConnectionTest, ApiResponse, CreateSystemAccountPayload, SystemAccountResult, SystemOrganization, SystemUser, TechnicalSettings } from '../types/api';

async function getData<T>(request: Promise<{ data: ApiResponse<T> }>): Promise<T> {
  const response = await request;
  if (!response.data.data) throw new Error(response.data.message ?? 'İşlem tamamlanamadı.');
  return response.data.data;
}

export const getSystemUsers = () => getData<SystemUser[]>(apiClient.get('/system/users'));
export const getSystemOrganization = () => getData<SystemOrganization>(apiClient.get('/system/organization'));
export const createSystemAccount = (input: CreateSystemAccountPayload) => getData<SystemAccountResult>(apiClient.post('/system/users', input));
export const resetSystemPassword = (userId: string) => getData<SystemAccountResult>(apiClient.post(`/system/users/${userId}/reset-password`));
export const assignDean = (userId: string, facultyId: string) => getData<object>(apiClient.post('/system/deans', { userId, facultyId }));
export const removeDean = (userId: string, facultyId: string) => getData<object>(apiClient.delete(`/system/deans/${userId}/faculties/${facultyId}`));
export const getTechnicalSettings = () => getData<TechnicalSettings>(apiClient.get('/system/settings'));
export const testAiConnection = () => getData<AiConnectionTest>(apiClient.post('/system/settings/ai-test'));
