/* Sistem Yöneticisi ekranlarının hesap, organizasyon ve teknik ayar verisini TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { assignDean, createSystemAccount, getSystemOrganization, getSystemUsers, getTechnicalSettings, removeDean, resetSystemPassword, testAiConnection } from '../services/systemApi';
import type { CreateSystemAccountPayload } from '../types/api';

const USERS_KEY = ['system-users'];
const ORGANIZATION_KEY = ['system-organization'];

export function useSystemUsers() {
  return useQuery({ queryKey: USERS_KEY, queryFn: getSystemUsers, retry: false });
}

export function useSystemOrganization() {
  return useQuery({ queryKey: ORGANIZATION_KEY, queryFn: getSystemOrganization, retry: false });
}

export function useCreateSystemAccount() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: CreateSystemAccountPayload) => createSystemAccount(input),
    onSuccess: () => Promise.all([queryClient.invalidateQueries({ queryKey: USERS_KEY }), queryClient.invalidateQueries({ queryKey: ORGANIZATION_KEY })]),
    gcTime: 0,
  });
}

export function useResetSystemPassword() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (userId: string) => resetSystemPassword(userId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: USERS_KEY }),
    gcTime: 0,
  });
}

export function useDeanActions() {
  const queryClient = useQueryClient();
  const onSuccess = () => Promise.all([queryClient.invalidateQueries({ queryKey: USERS_KEY }), queryClient.invalidateQueries({ queryKey: ORGANIZATION_KEY })]);
  const assign = useMutation({ mutationFn: (input: { userId: string; facultyId: string }) => assignDean(input.userId, input.facultyId), onSuccess });
  const remove = useMutation({ mutationFn: (input: { userId: string; facultyId: string }) => removeDean(input.userId, input.facultyId), onSuccess });
  return { assign, remove };
}

export function useTechnicalSettings() {
  return useQuery({ queryKey: ['system-settings'], queryFn: getTechnicalSettings, retry: false });
}

export function useAiConnectionTest() {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: testAiConnection, onSuccess: () => queryClient.invalidateQueries({ queryKey: ['audit-entries'] }), gcTime: 0 });
}
