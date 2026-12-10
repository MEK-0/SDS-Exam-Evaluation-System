/* Oturumu olmayan kullanıcıyı girişe, akademik ekranlarda Sistem Yöneticisini kendi ekranlarına yönlendirir. */
import { Navigate } from 'react-router-dom';
import { useSessionToken } from '../hooks/useSessionToken';
import { authStore } from '../services/authStore';
import { isSystemAdmin } from './permissions';

export function ProtectedRoute({ children }: { children: JSX.Element }) {
  const token = useSessionToken();
  return token ? children : <Navigate to="/login" replace />;
}

export function AcademicRoute({ children }: { children: JSX.Element }) {
  const token = useSessionToken();
  if (!token) return <Navigate to="/login" replace />;
  if (isSystemAdmin(authStore.getUser())) return <Navigate to="/sistem/kullanicilar" replace />;
  return children;
}
