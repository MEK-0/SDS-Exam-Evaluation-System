/* Ders ve akademik yıl API çağrılarını sunar. */
import { apiClient } from './apiClient';
import type { AcademicYear, ApiResponse, AssessmentPlan, AssistantCandidate, Course, CourseStaffMember, CreateCourseInput, OpenTermCoursesResult, SaveAssessmentPlanInput } from '../types/api';

export async function getCourses(): Promise<Course[]> { const response = await apiClient.get<ApiResponse<Course[]>>('/courses'); return response.data.data ?? []; }
export async function getAcademicYears(): Promise<AcademicYear[]> { const response = await apiClient.get<ApiResponse<AcademicYear[]>>('/academic-years'); return response.data.data ?? []; }
export async function getCourse(courseId: string): Promise<Course> { const response = await apiClient.get<ApiResponse<Course>>(`/courses/${courseId}`); if (!response.data.data) throw new Error(response.data.message ?? 'Ders bulunamadı.'); return response.data.data; }

export async function createCourse(input: CreateCourseInput): Promise<Course> {
  const response = await apiClient.post<ApiResponse<Course>>('/courses', input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Ders oluşturulamadı.');
  return response.data.data;
}

export async function openTermCourses(input: { departmentId: string; termId: string }): Promise<OpenTermCoursesResult> {
  const response = await apiClient.post<ApiResponse<OpenTermCoursesResult>>('/courses/open-term', input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Dönemin dersleri açılamadı.');
  return response.data.data;
}

export async function getCourseStaff(courseId: string): Promise<CourseStaffMember[]> {
  const response = await apiClient.get<ApiResponse<CourseStaffMember[]>>(`/courses/${courseId}/staff`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Ders personeli yüklenemedi.');
  return response.data.data;
}

export async function addAssistant(courseId: string, userId: string): Promise<void> {
  const response = await apiClient.post<ApiResponse<object>>(`/courses/${courseId}/assistants`, { userId });
  if (!response.data.success) throw new Error(response.data.message ?? 'Yardımcı atanamadı.');
}

export async function removeAssistant(courseId: string, userId: string): Promise<void> {
  const response = await apiClient.delete<ApiResponse<object>>(`/courses/${courseId}/assistants/${userId}`);
  if (!response.data.success) throw new Error(response.data.message ?? 'Yardımcı ataması kaldırılamadı.');
}

export async function getAssistantCandidates(courseId: string, search: string): Promise<AssistantCandidate[]> {
  const response = await apiClient.get<ApiResponse<AssistantCandidate[]>>(`/courses/${courseId}/assistant-candidates`, { params: { search } });
  if (!response.data.data) throw new Error(response.data.message ?? 'Aday kullanıcılar yüklenemedi.');
  return response.data.data;
}

export async function getAssessmentPlan(courseId: string): Promise<AssessmentPlan> {
  const response = await apiClient.get<ApiResponse<AssessmentPlan>>(`/courses/${courseId}/assessment-plan`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Değerlendirme planı yüklenemedi.');
  return response.data.data;
}

export async function saveAssessmentPlan(courseId: string, input: SaveAssessmentPlanInput): Promise<AssessmentPlan> {
  const response = await apiClient.put<ApiResponse<AssessmentPlan>>(`/courses/${courseId}/assessment-plan`, input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Değerlendirme planı kaydedilemedi.');
  return response.data.data;
}
