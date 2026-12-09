// Boş optik form PDF'ini sınav bazlı indirir.
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';

export const MIN_OPTICAL_QUESTIONS = 1;
export const MAX_OPTICAL_QUESTIONS = 40;
export const DEFAULT_OPTICAL_QUESTIONS = 25;

export interface OpticalFormRequest { examId: string; questionCount: number; booklet: boolean; }

export async function downloadOpticalForm(request: OpticalFormRequest): Promise<{ blob: Blob; fileName: string }> {
  try {
    const response = await apiClient.get<Blob>(`/exams/${request.examId}/optical-form`, {
      params: { questionCount: request.questionCount, booklet: request.booklet },
      responseType: 'blob',
    });
    return { blob: response.data, fileName: 'bos-optik-form.pdf' };
  } catch (error) {
    throw new Error(readServerMessage(error, 'Boş optik form indirilemedi.'));
  }
}
