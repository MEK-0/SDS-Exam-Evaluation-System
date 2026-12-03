/* Optik form şablonlarını ve sınava bağlama işlemini TanStack Query ile sunar. */
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import type { CopyOpticalTemplateRequest, SaveOpticalTemplateRequest } from '../types/api';
import { bindExamTemplate, clearDefaultOpticalTemplate, copyOpticalTemplate, createOpticalTemplate, getOpticalTemplates, getOpticalTemplateVersions, setDefaultOpticalTemplate, updateOpticalTemplate } from '../services/opticalTemplateApi';

export function useOpticalTemplates(courseId?: string) {
  return useQuery({
    queryKey: courseId ? ['optical-templates', 'course', courseId] : ['optical-templates'],
    queryFn: () => getOpticalTemplates(courseId),
    retry: false,
  });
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

export function useClearDefaultOpticalTemplate() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => clearDefaultOpticalTemplate(id),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['optical-templates'] }),
  });
}

export function useOpticalTemplateVersions(id: string) {
  return useQuery({ queryKey: ['optical-templates', id, 'versions'], queryFn: () => getOpticalTemplateVersions(id), enabled: Boolean(id), retry: false });
}

export function useCopyOpticalTemplate(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: CopyOpticalTemplateRequest) => copyOpticalTemplate(id, input),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['optical-templates'] }),
  });
}
