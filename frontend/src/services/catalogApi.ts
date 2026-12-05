// Katalog dersi ve dönemlik dersin öğrenme çıktısı sürümü API çağrılarını sunar.
import { apiClient } from './apiClient';
import type { ApiResponse, CatalogCourse, CatalogCourseDetail, ChangeOutcomeSetResult, CourseOutcomeSet, TermComparisonResponse } from '../types/api';

async function unwrap<T>(request: Promise<{ data: ApiResponse<T> }>): Promise<T> {
  const response = await request;
  if (!response.data.data) throw new Error(response.data.message ?? 'İşlem tamamlanamadı.');
  return response.data.data;
}

export const getCatalogCourses = (departmentId: string) =>
  unwrap<CatalogCourse[]>(apiClient.get(`/catalog/departments/${departmentId}/courses`));

export const getCatalogCourse = (catalogCourseId: string) =>
  unwrap<CatalogCourseDetail>(apiClient.get(`/catalog/courses/${catalogCourseId}`));

export const getCourseOutcomeSet = (courseId: string) =>
  unwrap<CourseOutcomeSet>(apiClient.get(`/courses/${courseId}/outcome-set`));

export const changeCourseOutcomeSet = (courseId: string, versionId: string) =>
  unwrap<ChangeOutcomeSetResult>(apiClient.put(`/courses/${courseId}/outcome-set`, { versionId, confirm: true }));

export const getTermComparison = (catalogCourseId: string) =>
  unwrap<TermComparisonResponse>(apiClient.get(`/catalog/courses/${catalogCourseId}/term-comparison`));
