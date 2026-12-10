// Ders, örnek kâğıt, kurum raporu ve ders değerlendirme API çağrılarını sunar.
import { apiClient } from './apiClient';
import { readServerMessage } from './apiError';
import { readFileName } from './contentDisposition';
import type {
  ApiResponse,
  CourseEvaluation,
  CourseOutcomeReport,
  DepartmentEvaluation,
  DepartmentReport,
  DownloadedReport,
  FacultyReport,
  ReportStudentOption,
  SamplePapers,
  SaveCourseEvaluationInput,
  StudentReport,
} from '../types/api';

async function unwrap<T>(request: () => Promise<{ data: ApiResponse<T> }>, fallback: string): Promise<T> {
  try {
    const response = await request();
    if (!response.data.data) throw new Error(response.data.message ?? fallback);
    return response.data.data;
  } catch (error) {
    throw new Error(readServerMessage(error, fallback));
  }
}

export const getReportStudents = (courseId: string) =>
  unwrap<ReportStudentOption[]>(() => apiClient.get(`/courses/${courseId}/reports/students`), 'Öğrenci listesi alınamadı.');

export const getStudentReport = (courseId: string, studentNumber: string) =>
  unwrap<StudentReport>(() => apiClient.get(`/courses/${courseId}/reports/student`, { params: { studentNumber } }), 'Öğrenci raporu alınamadı.');

export const getOutcomeReport = (courseId: string) =>
  unwrap<CourseOutcomeReport>(() => apiClient.get(`/courses/${courseId}/reports/outcomes`), 'Öğrenme çıktısı raporu alınamadı.');

export const getSamplePapers = (examId: string, perGroup: number) =>
  unwrap<SamplePapers>(() => apiClient.get(`/exams/${examId}/reports/sample-papers`, { params: { perGroup } }), 'Örnek kâğıtlar alınamadı.');

export const getDepartmentReport = (departmentId: string, termId: string) =>
  unwrap<DepartmentReport>(() => apiClient.get(`/reports/departments/${departmentId}`, { params: { termId } }), 'Bölüm raporu alınamadı.');

export const getFacultyReport = (facultyId: string, termId: string) =>
  unwrap<FacultyReport>(() => apiClient.get(`/reports/faculties/${facultyId}`, { params: { termId } }), 'Fakülte raporu alınamadı.');

export const getCourseEvaluation = (courseId: string) =>
  unwrap<CourseEvaluation>(() => apiClient.get(`/courses/${courseId}/evaluation`), 'Ders değerlendirmesi alınamadı.');

export const saveCourseEvaluation = (courseId: string, input: SaveCourseEvaluationInput) =>
  unwrap<CourseEvaluation>(() => apiClient.put(`/courses/${courseId}/evaluation`, input), 'Ders değerlendirmesi kaydedilemedi.');

export const getDepartmentEvaluation = (departmentId: string, termId: string) =>
  unwrap<DepartmentEvaluation>(
    () => apiClient.get(`/management/departments/${departmentId}/course-evaluations`, { params: { termId } }),
    'Bölüm değerlendirmesi alınamadı.',
  );

export async function downloadDepartmentEvaluation(departmentId: string, termId: string, courseId?: string): Promise<DownloadedReport> {
  const base = `/management/departments/${departmentId}/course-evaluations`;
  const path = courseId ? `${base}/${courseId}/export.pdf` : `${base}/export.zip`;
  try {
    const response = await apiClient.get<Blob>(path, { params: { termId }, responseType: 'blob' });
    const fallback = courseId ? 'donem-degerlendirmesi.pdf' : 'donem-degerlendirmeleri.zip';
    return { blob: response.data, fileName: readFileName(response.headers['content-disposition']) ?? fallback };
  } catch (error) {
    throw new Error(readServerMessage(error, 'Dosya indirilemedi.'));
  }
}
