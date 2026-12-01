// Denetim kaydı listeleme ve geri alma API çağrılarını sunar.
import { apiClient } from './apiClient';
import type { ApiResponse, AuditEntry, AuditEntryFilters, AuditEntryPage } from '../types/api';

function compactParams(filters: AuditEntryFilters): Record<string, string | number> {
  const params: Record<string, string | number> = { page: filters.page, pageSize: filters.pageSize };
  if (filters.from) params.from = filters.from;
  if (filters.to) params.to = filters.to;
  if (filters.action) params.action = filters.action;
  if (filters.actorUserId) params.actorUserId = filters.actorUserId;
  if (filters.targetType) params.targetType = filters.targetType;
  if (filters.courseId) params.courseId = filters.courseId;
  return params;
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
