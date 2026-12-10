// Sınav değerlendirme ve iyileştirme önerileri metninin durumunu, yapay zekâ taslağını ve onaylı kaydı API'den alır.
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';
import type { ApiResponse, CommentaryDraft, ExamCommentary, ExamCommentaryState } from '../types/api';

export async function getExamCommentary(examId: string): Promise<ExamCommentaryState> {
  try {
    const response = await apiClient.get<ApiResponse<ExamCommentaryState>>(`/exams/${examId}/commentary`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Değerlendirme alınamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Değerlendirme alınamadı.'));
  }
}

export async function createCommentaryDraft(examId: string): Promise<CommentaryDraft> {
  try {
    const response = await apiClient.post<ApiResponse<CommentaryDraft>>(`/exams/${examId}/commentary/draft`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Taslak oluşturulamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Taslak oluşturulamadı.'));
  }
}

export async function saveExamCommentary(examId: string, text: string, draftId: string | null): Promise<ExamCommentary> {
  try {
    const response = await apiClient.put<ApiResponse<ExamCommentary>>(`/exams/${examId}/commentary`, { text, draftId });
    if (!response.data.data) throw new Error(response.data.message ?? 'Değerlendirme kaydedilemedi.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Değerlendirme kaydedilemedi.'));
  }
}
