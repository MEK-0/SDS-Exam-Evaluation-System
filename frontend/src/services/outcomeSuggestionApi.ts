// Yapay zekâ ile öğrenme çıktısı önerisi durumunu, öneri üretimini ve kabul bildirimini çağırır.
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';
import type { ApiResponse, OutcomeSuggestionResult, OutcomeSuggestionStatus } from '../types/api';

export async function getOutcomeSuggestionStatus(examId: string): Promise<OutcomeSuggestionStatus> {
  try {
    const response = await apiClient.get<ApiResponse<OutcomeSuggestionStatus>>(`/exams/${examId}/outcome-suggestions/status`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Yapay zekâ durumu alınamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Yapay zekâ durumu alınamadı.'));
  }
}

export async function requestOutcomeSuggestions(examId: string): Promise<OutcomeSuggestionResult> {
  try {
    const response = await apiClient.post<ApiResponse<OutcomeSuggestionResult>>(`/exams/${examId}/outcome-suggestions`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Öneriler alınamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Öneriler alınamadı.'));
  }
}

export async function reportAcceptedSuggestions(examId: string, acceptedCount: number, changedCount: number): Promise<void> {
  try {
    await apiClient.post(`/exams/${examId}/outcome-suggestions/accepted`, { acceptedCount, changedCount });
  } catch (error) {
    throw new Error(readServerMessage(error, 'Kabul bilgisi kaydedilemedi.'));
  }
}
