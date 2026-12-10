// Dönem değerlendirme ve iyileştirme önerileri metninin durumunu, yapay zekâ taslağını ve onaylı kaydı API'den alır.
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';
import type { ApiResponse, CommentaryDraft, ExamCommentary, TermCommentaryState } from '../types/api';

export async function getTermCommentary(courseId: string): Promise<TermCommentaryState> {
  try {
    const response = await apiClient.get<ApiResponse<TermCommentaryState>>(`/courses/${courseId}/term-commentary`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Değerlendirme alınamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Değerlendirme alınamadı.'));
  }
}

export async function createTermCommentaryDraft(courseId: string): Promise<CommentaryDraft> {
  try {
    const response = await apiClient.post<ApiResponse<CommentaryDraft>>(`/courses/${courseId}/term-commentary/draft`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Taslak oluşturulamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Taslak oluşturulamadı.'));
  }
}

export async function saveTermCommentary(courseId: string, text: string, draftId: string | null): Promise<ExamCommentary> {
  try {
    const response = await apiClient.put<ApiResponse<ExamCommentary>>(`/courses/${courseId}/term-commentary`, { text, draftId });
    if (!response.data.data) throw new Error(response.data.message ?? 'Değerlendirme kaydedilemedi.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Değerlendirme kaydedilemedi.'));
  }
}
