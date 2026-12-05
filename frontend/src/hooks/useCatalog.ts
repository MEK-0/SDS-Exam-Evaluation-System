// Katalog dersleri ve öğrenme çıktısı sürümü sorgularını TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { changeCourseOutcomeSet, getCatalogCourses, getCourseOutcomeSet, getTermComparison } from '../services/catalogApi';

export function useCatalogCourses(departmentId: string, enabled = true) {
  return useQuery({
    queryKey: ['catalog', departmentId, 'courses'],
    queryFn: () => getCatalogCourses(departmentId),
    enabled: enabled && Boolean(departmentId),
    retry: false,
  });
}

export function useCourseOutcomeSet(courseId: string, enabled: boolean) {
  return useQuery({
    queryKey: ['courses', courseId, 'outcome-set'],
    queryFn: () => getCourseOutcomeSet(courseId),
    enabled: enabled && Boolean(courseId),
    retry: false,
  });
}

export function useTermComparison(catalogCourseId: string) {
  return useQuery({
    queryKey: ['catalog', 'courses', catalogCourseId, 'term-comparison'],
    queryFn: () => getTermComparison(catalogCourseId),
    enabled: Boolean(catalogCourseId),
    retry: false,
  });
}

export function useChangeOutcomeSet(courseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (versionId: string) => changeCourseOutcomeSet(courseId, versionId),
    onSuccess: async data => {
      queryClient.setQueryData(['courses', courseId, 'outcome-set'], data.outcomeSet);
      await queryClient.invalidateQueries({ queryKey: ['courses', courseId] });
      await queryClient.invalidateQueries({ queryKey: ['exams'] });
    },
  });
}
