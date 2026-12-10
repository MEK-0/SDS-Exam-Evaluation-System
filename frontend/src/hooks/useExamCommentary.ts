// Sınav değerlendirme metninin durumunu, yapay zekâ taslağını ve onaylı kaydı TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { createCommentaryDraft, getExamCommentary, saveExamCommentary } from '../services/examCommentaryApi';

export function useExamCommentary(examId: string) {
  return useQuery({
    queryKey: ['exams', examId, 'commentary'],
    queryFn: () => getExamCommentary(examId),
    enabled: Boolean(examId),
    retry: false,
  });
}

export function useCreateCommentaryDraft(examId: string) {
  return useMutation({ mutationFn: () => createCommentaryDraft(examId) });
}

export function useSaveExamCommentary(examId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { text: string; draftId: string | null }) => saveExamCommentary(examId, input.text, input.draftId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['exams', examId, 'commentary'] }),
  });
}
