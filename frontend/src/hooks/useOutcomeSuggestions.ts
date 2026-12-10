// Yapay zekâ ÖÇ önerisi durumunu, öneri isteğini ve kabul bildirimini TanStack Query ile sunar.
import { useMutation, useQuery } from '@tanstack/react-query';
import { getOutcomeSuggestionStatus, reportAcceptedSuggestions, requestOutcomeSuggestions } from '../services/outcomeSuggestionApi';

export function useOutcomeSuggestionStatus(examId: string) {
  return useQuery({
    queryKey: ['exams', examId, 'outcome-suggestion-status'],
    queryFn: () => getOutcomeSuggestionStatus(examId),
    enabled: Boolean(examId),
    retry: false,
  });
}

export function useRequestOutcomeSuggestions(examId: string) {
  return useMutation({ mutationFn: () => requestOutcomeSuggestions(examId) });
}

export function useReportAcceptedSuggestions(examId: string) {
  return useMutation({ mutationFn: (input: { acceptedCount: number; changedCount: number }) => reportAcceptedSuggestions(examId, input.acceptedCount, input.changedCount) });
}
