// Sınav soru dosyası yükleme, listeleme, indirme, ayrıştırma önizlemesi ve onay API çağrılarını sunar.
import type { ApiResponse, ApprovedQuestion, QuestionPaperApproval, QuestionPaperList, QuestionPaperPreview } from '../types/api';
import { apiClient } from './apiClient';

export async function getQuestionPapers(examId: string): Promise<QuestionPaperList> {
  const response = await apiClient.get<ApiResponse<QuestionPaperList>>(`/exams/${examId}/question-papers`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınav kağıtları alınamadı.');
  return response.data.data;
}

export async function uploadQuestionPaper(examId: string, file: File): Promise<QuestionPaperPreview> {
  const formData = new FormData();
  formData.append('file', file);
  const response = await apiClient.post<ApiResponse<QuestionPaperPreview>>(`/exams/${examId}/question-papers`, formData, {
    headers: { 'Content-Type': 'multipart/form-data' },
  });
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınav kağıdı yüklenemedi.');
  return response.data.data;
}

export async function downloadQuestionPaper(examId: string, paperId: string): Promise<Blob> {
  const response = await apiClient.get<Blob>(`/exams/${examId}/question-papers/${paperId}/download`, { responseType: 'blob' });
  return response.data;
}

export async function getQuestionPaperPreview(examId: string, paperId: string): Promise<QuestionPaperPreview> {
  const response = await apiClient.get<ApiResponse<QuestionPaperPreview>>(`/exams/${examId}/question-papers/${paperId}/preview`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Ayrıştırma sonucu alınamadı.');
  return response.data.data;
}

export async function approveQuestionPaper(examId: string, paperId: string, questions: ApprovedQuestion[]): Promise<QuestionPaperApproval> {
  const response = await apiClient.post<ApiResponse<QuestionPaperApproval>>(`/exams/${examId}/question-papers/${paperId}/approval`, { questions });
  if (!response.data.data) throw new Error(response.data.message ?? 'Sorular onaylanamadı.');
  return response.data.data;
}
