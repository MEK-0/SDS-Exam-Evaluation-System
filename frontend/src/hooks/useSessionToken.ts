/* Oturum token'ını izler; oturum temizlendiğinde bileşeni yeniden çizdirir. */
import { useSyncExternalStore } from 'react';
import { authStore } from '../services/authStore';

export function useSessionToken(): string | null {
  return useSyncExternalStore(authStore.subscribe, authStore.getToken);
}
