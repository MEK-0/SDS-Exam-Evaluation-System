/* Yönetim paneli için notlandırma politikası ve şifre sıfırlama taleplerini TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { approveResetRequest, getGradingPolicy, getResetRequests, rejectResetRequest, updateGradingPolicy } from '../services/adminApi';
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
