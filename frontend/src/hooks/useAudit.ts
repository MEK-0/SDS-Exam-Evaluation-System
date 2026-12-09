// Denetim kaydı listesini ve geri alma işlemini TanStack Query ile sunar.
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { exportAuditEntries, getAuditEntries, undoAuditEntry } from '../services/auditApi';
import type { AuditExportFilters } from '../services/auditApi';
import type { AuditEntryFilters } from '../types/api';

export function useAuditEntries(filters: AuditEntryFilters) {
  return useQuery({
    queryKey: ['audit-entries', filters],
    queryFn: () => getAuditEntries(filters),
    placeholderData: keepPreviousData,
    retry: false,
  });
}

export function useUndoAuditEntry() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { id: string; reason: string }) => undoAuditEntry(input.id, input.reason),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['audit-entries'] }),
  });
}

export function useExportAuditEntries() {
  return useMutation({ mutationFn: (filters: AuditExportFilters) => exportAuditEntries(filters) });
}
