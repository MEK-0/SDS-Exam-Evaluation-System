/* Ders ve akademik yıl API çağrılarını sunar. */
import { apiClient } from './apiClient';
import type { AcademicYear, ApiResponse, Course, CourseStaffMember } from '../types/api';

export async function getCourses(): Promise<Course[]> { const response = await apiClient.get<ApiResponse<Course[]>>('/courses'); return response.data.data ?? []; }
export async function getAcademicYears(): Promise<AcademicYear[]> { const response = await apiClient.get<ApiResponse<AcademicYear[]>>('/academic-years'); return response.data.data ?? []; }
export async function getCourse(courseId: string): Promise<Course> { const response = await apiClient.get<ApiResponse<Course>>(`/courses/${courseId}`); if (!response.data.data) throw new Error(response.data.message ?? 'Ders bulunamadı.'); return response.data.data; }
export async function createCourse(input: { code: string; name: string; academicYearId: string; departmentId?: string }): Promise<Course> { const response = await apiClient.post<ApiResponse<Course>>('/courses', input); if (!response.data.data) throw new Error(response.data.message ?? 'Ders oluşturulamadı.'); return response.data.data; }
export async function assignInstructor(courseId: string, userId: string): Promise<void> { const response = await apiClient.post<ApiResponse<object>>(`/courses/${courseId}/instructors`, { userId }); if (!response.data.success) throw new Error(response.data.message ?? 'Öğretim elemanı atanamadı.'); }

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
