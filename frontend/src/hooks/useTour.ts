/* Tur tercihlerini TanStack Query ile okur; kaydetme anında önbelleği günceller ve sunucuyla eşitler. */
import { useCallback } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import * as tourApi from '../services/tourApi';
import type { TourPreferences } from '../types/api';

export const tourKey = (userId: string | null) => ['tour-preferences', userId];

export function useTourPreferences(userId: string | null) {
  return useQuery({ queryKey: tourKey(userId), queryFn: tourApi.getTourPreferences, enabled: Boolean(userId), retry: false, staleTime: Infinity });
}

export function useUpdateTourPreferences(userId: string | null) {
  const queryClient = useQueryClient();
  const mutation = useMutation({
    mutationFn: (preferences: TourPreferences) => tourApi.saveTourPreferences(preferences),
    onSuccess: saved => queryClient.setQueryData(tourKey(userId), saved),
    onError: () => queryClient.invalidateQueries({ queryKey: tourKey(userId) }),
  });
  const { mutate } = mutation;
  const update = useCallback((change: (current: TourPreferences) => TourPreferences) => {
    const current = queryClient.getQueryData<TourPreferences>(tourKey(userId));
    if (!current) return;
    const next = change(current);
    queryClient.setQueryData(tourKey(userId), next);
    mutate(next);
  }, [mutate, queryClient, userId]);
  return { update, isPending: mutation.isPending };
}
