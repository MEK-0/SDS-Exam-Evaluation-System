/* Optik form şablonlarını listeleme ve sınava bağlama API çağrılarını sunar. */
import { apiClient } from './apiClient';
import type { ApiResponse, Exam, OpticalTemplate, SaveOpticalTemplateRequest } from '../types/api';

export async function getOpticalTemplates(): Promise<OpticalTemplate[]> {
  const response = await apiClient.get<ApiResponse<OpticalTemplate[]>>('/optical-templates');
  if (!response.data.data) throw new Error(response.data.message ?? 'Optik form şablonları alınamadı.');
  return response.data.data;
}

export async function bindExamTemplate(examId: string, templateId: string): Promise<Exam> {
  const response = await apiClient.put<ApiResponse<Exam>>(`/exams/${examId}/optical-template`, { templateId });
  if (!response.data.data) throw new Error(response.data.message ?? 'Optik form şablonu sınava bağlanamadı.');
  return response.data.data;
}

export async function createOpticalTemplate(input: SaveOpticalTemplateRequest): Promise<OpticalTemplate> {
  const response = await apiClient.post<ApiResponse<OpticalTemplate>>('/optical-templates', input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Optik form şablonu oluşturulamadı.');
  return response.data.data;
}

export async function updateOpticalTemplate(id: string, input: SaveOpticalTemplateRequest): Promise<OpticalTemplate> {
  const response = await apiClient.put<ApiResponse<OpticalTemplate>>(`/optical-templates/${id}`, input);
  if (!response.data.data) throw new Error(response.data.message ?? 'Optik form şablonu kaydedilemedi.');
  return response.data.data;
}

export async function setDefaultOpticalTemplate(id: string): Promise<OpticalTemplate> {
  const response = await apiClient.post<ApiResponse<OpticalTemplate>>(`/optical-templates/${id}/default`);
  if (!response.data.data) throw new Error(response.data.message ?? 'Varsayılan optik form güncellenemedi.');
  return response.data.data;
}
