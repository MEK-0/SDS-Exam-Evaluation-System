/* Yönetim rolü olmayan kullanıcıyı ders panosuna, oturumsuz kullanıcıyı girişe yönlendirir. */
import type { PropsWithChildren } from 'react';
import { Navigate } from 'react-router-dom';
import { authStore } from '../services/authStore';
import { canAccessManagement } from './permissions';

export function ManagementRoute({ children }: PropsWithChildren) {
  if (!authStore.getToken()) return <Navigate to="/login" replace />;
  if (!canAccessManagement(authStore.getUser())) return <Navigate to="/dashboard" replace />;
  return <>{children}</>;
}
