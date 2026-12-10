// Ders raporunun bölüm başkanlığına gönderimi, geri çekilmesi, revizyon isteği ve kabulü için API çağrılarını sunar.
import { apiClient } from './apiClient';
import type { ApiResponse, PendingReviewCount, ReportSubmission } from '../types/api';

async function getData<T>(request: Promise<{ data: ApiResponse<T> }>): Promise<T> {
  const response = await request;
  if (!response.data.data) throw new Error(response.data.message ?? 'İşlem tamamlanamadı.');
  return response.data.data;
}

const base = (courseId: string) => `/courses/${courseId}/report-submission`;

export const getReportSubmission = (courseId: string) => getData<ReportSubmission>(apiClient.get(base(courseId)));
export const submitReport = (courseId: string) => getData<ReportSubmission>(apiClient.post(`${base(courseId)}/submit`));
export const withdrawReport = (courseId: string) => getData<ReportSubmission>(apiClient.post(`${base(courseId)}/withdraw`));
export const requestReportRevision = (courseId: string, note: string) => getData<ReportSubmission>(apiClient.post(`${base(courseId)}/request-revision`, { note }));
export const acceptReport = (courseId: string) => getData<ReportSubmission>(apiClient.post(`${base(courseId)}/accept`));
export const getPendingReviewCount = () => getData<PendingReviewCount>(apiClient.get('/report-submissions/pending-count'));
