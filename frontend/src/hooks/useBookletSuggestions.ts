// Kitapçık eşleme önerisi üretme, onaylama ve reddetme işlemlerini TanStack Query ile sunar.
import { useMutation, useQueryClient } from '@tanstack/react-query';
import { approveBookletSuggestions, rejectBookletSuggestions, suggestBookletMappings } from '../services/bookletSuggestionApi';
import type { ApproveBookletSuggestionInput, LearningOutcomePage } from '../types/api';

function useMappingMutation<T>(examId: string, run: (input: T) => Promise<LearningOutcomePage>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: page => {
      queryClient.setQueryData(['exams', examId, 'learning-outcomes'], page);
      return queryClient.invalidateQueries({ queryKey: ['exams', examId, 'learning-outcomes'] });
    },
  });
}

export function useSuggestBookletMappings(examId: string) {
  return useMappingMutation<void>(examId, () => suggestBookletMappings(examId));
}

export function useApproveBookletSuggestions(examId: string) {
  return useMappingMutation<ApproveBookletSuggestionInput[]>(examId, items => approveBookletSuggestions(examId, items));
}

export function useRejectBookletSuggestions(examId: string) {
  return useMappingMutation<{ bookletCode: string; numbers: number[] }>(examId, input => rejectBookletSuggestions(examId, input.bookletCode, input.numbers));
}
