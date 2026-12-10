// Sınav soru dosyası yükleme, listeleme, indirme, ayrıştırma önizlemesi ve onay API çağrılarını sunar.
import type { ApiResponse, ApprovedQuestion, QuestionPaperAiParse, QuestionPaperApproval, QuestionPaperList, QuestionPaperPreview } from '../types/api';
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';

export async function getQuestionPapers(examId: string): Promise<QuestionPaperList> {
  const response = await apiClient.get<ApiResponse<QuestionPaperList>>(`/exams/${examId}/question-papers`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınav kağıtları alınamadı.');
  return response.data.data;
}

export async function uploadQuestionPaper(examId: string, file: File, bookletCode?: string): Promise<QuestionPaperPreview> {
  const formData = new FormData();
  formData.append('file', file);
  const response = await apiClient.post<ApiResponse<QuestionPaperPreview>>(`/exams/${examId}/question-papers`, formData, {
    headers: { 'Content-Type': 'multipart/form-data' },
    params: bookletCode ? { bookletCode } : undefined,
  });
  if (!response.data.data) throw new Error(response.data.message ?? 'Sınav kağıdı yüklenemedi.');
  return response.data.data;
}

export async function deleteQuestionPaper(examId: string, paperId: string): Promise<void> {
  try {
    await apiClient.delete(`/exams/${examId}/question-papers/${paperId}`);
  } catch (error) {
    throw new Error(readServerMessage(error, 'Sınav kağıdı silinemedi.'));
  }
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

export async function aiParseQuestionPaper(examId: string, paperId: string): Promise<QuestionPaperAiParse> {
  try {
    const response = await apiClient.post<ApiResponse<QuestionPaperAiParse>>(`/exams/${examId}/question-papers/${paperId}/ai-parse`);
    if (!response.data.data) throw new Error(response.data.message ?? 'Yapay zekâ ile ayrıştırılamadı.');
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, 'Yapay zekâ ile ayrıştırılamadı.'));
  }
}
