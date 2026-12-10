/* Yalnız Sistem Yöneticisi rolüne açık rotaları korur; diğer kullanıcıları kendi ana sayfasına yönlendirir. */
import type { PropsWithChildren } from 'react';
import { Navigate } from 'react-router-dom';
import { useSessionToken } from '../hooks/useSessionToken';
import { authStore } from '../services/authStore';
import { homePathFor } from './homePath';
import { isSystemAdmin } from './permissions';

export function SystemRoute({ children }: PropsWithChildren) {
  const token = useSessionToken();
  if (!token) return <Navigate to="/login" replace />;
  const user = authStore.getUser();
  if (!isSystemAdmin(user)) return <Navigate to={homePathFor(user)} replace />;
  return <>{children}</>;
}
