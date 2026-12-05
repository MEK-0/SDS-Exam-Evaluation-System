// Soru bankasının süzmeli ve sayfalı API çağrısını sunar.
import { apiClient } from './apiClient';
import type { ApiResponse, QuestionBankFilters, QuestionBankResponse } from '../types/api';

export async function getQuestionBank(filters: QuestionBankFilters): Promise<QuestionBankResponse> {
  const params = {
    search: filters.search || undefined,
    catalogCourseId: filters.catalogCourseId || undefined,
    outcomeId: filters.outcomeId || undefined,
    difficultyLevel: filters.difficultyLevel ?? undefined,
    page: filters.page,
    pageSize: filters.pageSize,
  };
  const response = await apiClient.get<ApiResponse<QuestionBankResponse>>('/question-bank', { params });
  if (!response.data.data) throw new Error(response.data.message ?? 'Soru bankası alınamadı.');
  return response.data.data;
}
