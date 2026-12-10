// Dönem değerlendirme metninin durumunu, yapay zekâ taslağını ve onaylı kaydı TanStack Query ile sunar.
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { createTermCommentaryDraft, getTermCommentary, saveTermCommentary } from '../services/termCommentaryApi';

export function useTermCommentary(courseId: string) {
  return useQuery({
    queryKey: ['courses', courseId, 'term-commentary'],
    queryFn: () => getTermCommentary(courseId),
    enabled: Boolean(courseId),
    retry: false,
  });
}

export function useCreateTermCommentaryDraft(courseId: string) {
  return useMutation({ mutationFn: () => createTermCommentaryDraft(courseId) });
}

export function useSaveTermCommentary(courseId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: { text: string; draftId: string | null }) => saveTermCommentary(courseId, input.text, input.draftId),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['courses', courseId, 'term-commentary'] }),
  });
}
