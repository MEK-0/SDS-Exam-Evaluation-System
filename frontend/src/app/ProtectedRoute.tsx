/* Oturumu olmayan ya da oturumu sona eren kullanıcıyı giriş ekranına yönlendirir. */
import { Navigate } from 'react-router-dom';
import { useSessionToken } from '../hooks/useSessionToken';

export function ProtectedRoute({ children }: { children: JSX.Element }) {
  const token = useSessionToken();
  return token ? children : <Navigate to="/login" replace />;
}
