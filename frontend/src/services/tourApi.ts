/* Oturum sahibinin tanıtım turu tercihlerini okuyan ve kaydeden API çağrılarını sunar. */
import { apiClient } from './apiClient';
import type { ApiResponse, TourPreferences } from '../types/api';

async function unwrap(request: Promise<{ data: ApiResponse<TourPreferences> }>): Promise<TourPreferences> {
  const response = await request;
  if (!response.data.data) throw new Error(response.data.message ?? 'Tur tercihleri alınamadı.');
  return response.data.data;
}

export const getTourPreferences = () => unwrap(apiClient.get('/me/tour'));

export const saveTourPreferences = (preferences: TourPreferences) => unwrap(apiClient.put('/me/tour', preferences));
