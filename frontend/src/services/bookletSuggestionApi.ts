// Kitapçık soru ve şık eşleme önerilerini üretme, onaylama ve reddetme API çağrılarını sunar.
import type { ApiResponse, ApproveBookletSuggestionInput, LearningOutcomePage } from '../types/api';
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';

async function send(path: string, body: unknown, fallback: string): Promise<LearningOutcomePage> {
  try {
    const response = await apiClient.post<ApiResponse<LearningOutcomePage>>(path, body);
    if (!response.data.data) throw new Error(response.data.message ?? fallback);
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, fallback));
  }
}

export function suggestBookletMappings(examId: string): Promise<LearningOutcomePage> {
  return send(`/exams/${examId}/booklet-mapping-suggestions`, undefined, 'Eşleme önerisi üretilemedi.');
}

export function approveBookletSuggestions(examId: string, items: ApproveBookletSuggestionInput[]): Promise<LearningOutcomePage> {
  return send(`/exams/${examId}/booklet-mapping-suggestions/approve`, { items }, 'Eşlemeler onaylanamadı.');
}

export function rejectBookletSuggestions(examId: string, bookletCode: string, bookletQuestionNumbers: number[]): Promise<LearningOutcomePage> {
  return send(`/exams/${examId}/booklet-mapping-suggestions/reject`, { bookletCode, bookletQuestionNumbers }, 'Öneriler reddedilemedi.');
}
