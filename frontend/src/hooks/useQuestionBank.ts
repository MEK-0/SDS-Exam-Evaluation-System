// Soru bankası sorgusunu TanStack Query ile sunar.
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { getQuestionBank } from '../services/questionBankApi';
import type { QuestionBankFilters } from '../types/api';

export function useQuestionBank(filters: QuestionBankFilters) {
  return useQuery({
    queryKey: ['question-bank', filters],
    queryFn: () => getQuestionBank(filters),
    placeholderData: keepPreviousData,
    retry: false,
  });
}
