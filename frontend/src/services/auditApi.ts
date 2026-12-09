// Denetim kaydı listeleme, PDF dışa aktarma ve geri alma API çağrılarını sunar.
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';
import type { ApiResponse, AuditEntry, AuditEntryFilters, AuditEntryPage } from '../types/api';

export type AuditExportFilters = Omit<AuditEntryFilters, 'page' | 'pageSize'>;

function compactFilters(filters: AuditExportFilters): Record<string, string> {
  const params: Record<string, string> = {};
  if (filters.from) params.from = filters.from;
  if (filters.to) params.to = filters.to;
  if (filters.action) params.action = filters.action;
  if (filters.actorUserId) params.actorUserId = filters.actorUserId;
  if (filters.targetType) params.targetType = filters.targetType;
  if (filters.courseId) params.courseId = filters.courseId;
  return params;
}

function compactParams(filters: AuditEntryFilters): Record<string, string | number> {
  return { page: filters.page, pageSize: filters.pageSize, ...compactFilters(filters) };
}

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

export function auditExportFileName(date: Date): string {
  return `islem-kayitlari-${date.getFullYear()}${pad(date.getMonth() + 1)}${pad(date.getDate())}.pdf`;
}

export async function exportAuditEntries(filters: AuditExportFilters): Promise<{ blob: Blob; fileName: string }> {
  try {
    const response = await apiClient.get<Blob>('/admin/audit-entries/export', {
      params: { ...compactFilters(filters), format: 'pdf' },
      responseType: 'blob',
    });
    return { blob: response.data, fileName: auditExportFileName(new Date()) };
  } catch (error) {
    throw new Error(readServerMessage(error, 'İşlem kayıtları indirilemedi.'));
  }
}

export async function getAuditEntries(filters: AuditEntryFilters): Promise<AuditEntryPage> {
  const response = await apiClient.get<ApiResponse<AuditEntryPage>>('/admin/audit-entries', { params: compactParams(filters) });
  if (!response.data.data) throw new Error(response.data.message ?? 'Denetim kayıtları alınamadı.');
  return response.data.data;
}

export async function undoAuditEntry(id: string, reason: string): Promise<AuditEntry> {
  const response = await apiClient.post<ApiResponse<AuditEntry>>(`/admin/audit-entries/${id}/undo`, { reason });
  if (!response.data.data) throw new Error(response.data.message ?? 'İşlem geri alınamadı.');
  return response.data.data;
}
