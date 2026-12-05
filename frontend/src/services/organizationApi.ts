// Fakülte, bölüm, akademik yıl, dönem ve yönetim rolü API çağrılarını sunar.
import { apiClient } from './apiClient';
import type { AcademicYearNode, ApiResponse, DepartmentNode, Organization, TermClosePreview, TermNode, TermSeason, TermStatus } from '../types/api';

async function unwrap<T>(request: Promise<{ data: ApiResponse<T> }>): Promise<T> {
  const response = await request;
  if (!response.data.data) throw new Error(response.data.message ?? 'İşlem tamamlanamadı.');
  return response.data.data;
}

export const getOrganization = () => unwrap<Organization>(apiClient.get('/organization'));

export const createAcademicYear = (input: { name: string; isActive: boolean }) =>
  unwrap<AcademicYearNode>(apiClient.post('/organization/academic-years', input));

export const createTerm = (input: { academicYearId: string; season: TermSeason }) =>
  unwrap<TermNode>(apiClient.post('/organization/terms', input));

export const getClosePreview = (termId: string) =>
  unwrap<TermClosePreview>(apiClient.get(`/organization/terms/${termId}/close-preview`));

export const changeTermStatus = (termId: string, status: TermStatus, confirmIncomplete = false) =>
  unwrap<TermNode>(apiClient.put(`/organization/terms/${termId}/status`, confirmIncomplete ? { status, confirmIncomplete } : { status }));

export const createDepartment = (facultyId: string, name: string) =>
  unwrap<DepartmentNode>(apiClient.post(`/organization/faculties/${facultyId}/departments`, { name }));

export const renameDepartment = (departmentId: string, name: string) =>
  unwrap<DepartmentNode>(apiClient.put(`/organization/departments/${departmentId}`, { name }));

export const assignDepartmentHead = (departmentId: string, userId: string) =>
  unwrap<object>(apiClient.post(`/organization/departments/${departmentId}/heads`, { userId }));

export const removeDepartmentHead = (departmentId: string, userId: string) =>
  unwrap<object>(apiClient.delete(`/organization/departments/${departmentId}/heads/${userId}`));

export const grantDean = (facultyId: string, userId: string) =>
  unwrap<object>(apiClient.post(`/organization/faculties/${facultyId}/deans`, { userId }));

export const revokeDean = (facultyId: string, userId: string) =>
  unwrap<object>(apiClient.delete(`/organization/faculties/${facultyId}/deans/${userId}`));
