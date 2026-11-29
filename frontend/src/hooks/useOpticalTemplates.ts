/* Optik form şablonlarını ve sınava bağlama işlemini TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { SaveOpticalTemplateRequest } from '../types/api';
import { bindExamTemplate, createOpticalTemplate, getOpticalTemplates, setDefaultOpticalTemplate, updateOpticalTemplate } from '../services/opticalTemplateApi';

export function useOpticalTemplates() {
  return useQuery({ queryKey: ['optical-templates'], queryFn: getOpticalTemplates, retry: false });
}

export function useBindExamTemplate(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (templateId: string) => bindExamTemplate(examId, templateId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['exams', examId] }),
  });
}

export function useCreateOpticalTemplate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: SaveOpticalTemplateRequest) => createOpticalTemplate(input),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['optical-templates'] }),
  });
}

export function useUpdateOpticalTemplate(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: SaveOpticalTemplateRequest) => updateOpticalTemplate(id, input),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['optical-templates'] }),
  });
}

export function useSetDefaultOpticalTemplate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => setDefaultOpticalTemplate(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['optical-templates'] }),
  });
}
