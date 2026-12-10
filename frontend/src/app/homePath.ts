/* Giriş sonrası açılacak sayfayı rollerden belirler: yalnız yönetim rolü olan kullanıcı yönetim paneline gider. */
import type { AuthUser } from '../types/api';
import { canAccessManagement, isStaff, isSystemAdmin } from './permissions';

export function homePathFor(user: Pick<AuthUser, 'roles' | 'managedDepartmentIds' | 'managedFacultyIds'> | null | undefined): string {
  if (isSystemAdmin(user)) return '/sistem/kullanicilar';
  return canAccessManagement(user) && !isStaff(user) ? '/yonetim' : '/dashboard';
}
