/* Yönetim paneli için notlandırma politikası ve şifre sıfırlama taleplerini TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { approveResetRequest, getGradingPolicy, getResetRequests, getUserRoleAssignments, rejectResetRequest, updateGradingPolicy, updateManagedUser } from '../services/adminApi';
import type { UpdateManagedUserInput } from '../services/adminApi';
import type { GradingPolicy } from '../types/api';

export function useGradingPolicy() {
  return useQuery({ queryKey: ['grading-policy'], queryFn: getGradingPolicy, retry: false });
}

export function useUpdateGradingPolicy() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: Omit<GradingPolicy, 'id' | 'updatedAt'>) => updateGradingPolicy(input),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['grading-policy'] }),
  });
}

export function useResetRequests(status: string) {
  return useQuery({ queryKey: ['admin-resets', status], queryFn: () => getResetRequests(status), retry: false });
}

export function useResolveResetRequest() {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: ['admin-resets'] });
  const approve = useMutation({ mutationFn: (id: string) => approveResetRequest(id), onSuccess });
  const reject = useMutation({ mutationFn: (id: string) => rejectResetRequest(id), onSuccess });
  return { approve, reject };
}

export function useUserRoleAssignments(userId: string, enabled: boolean) {
  return useQuery({
    queryKey: ['admin-user-role-assignments', userId],
    queryFn: () => getUserRoleAssignments(userId),
    enabled,
    retry: false,
  });
}

export function useUpdateManagedUser(userId: string, onSaved: () => void) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: UpdateManagedUserInput) => updateManagedUser(userId, input),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['admin-users'] });
      queryClient.invalidateQueries({ queryKey: ['admin-user-role-assignments', userId] });
      onSaved();
    },
  });
}
