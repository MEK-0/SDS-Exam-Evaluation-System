// Bologna önizleme, onay, şablon ve koordinatör hesabı işlemlerini TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import * as bolognaApi from '../services/bolognaApi';

const missingKey = (departmentId: string) => ['missing-coordinators', departmentId];

export function useBolognaPreview(departmentId: string) {
  return useMutation({
    mutationFn: (file: File | null) => file
      ? bolognaApi.previewFromFile(departmentId, file)
      : bolognaApi.previewFromBologna(departmentId),
  });
}

export function useApplyBologna(departmentId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { previewId: string; courseCodes: string[] }) => bolognaApi.applyBolognaPreview(departmentId, input),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['catalog', departmentId] });
      await queryClient.invalidateQueries({ queryKey: missingKey(departmentId) });
    },
  });
}

export function useBolognaTemplate() {
  return useMutation({ mutationFn: bolognaApi.downloadBolognaTemplate });
}

export function useMissingCoordinators(departmentId: string) {
  return useQuery({
    queryKey: missingKey(departmentId),
    queryFn: () => bolognaApi.getMissingCoordinators(departmentId),
    retry: false,
  });
}

export function useCreateCoordinatorAccounts(departmentId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (usernames: string[]) => bolognaApi.createCoordinatorAccounts(departmentId, usernames),
    gcTime: 0,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: missingKey(departmentId) });
      void queryClient.invalidateQueries({ queryKey: ['catalog', departmentId] });
      void queryClient.invalidateQueries({ queryKey: ['admin-users'] });
    },
  });
}
