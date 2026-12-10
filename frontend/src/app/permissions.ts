/* Rol bazlı görünürlük kararlarını ve rol rozeti metnini roles[] ile kapsam alanlarından türetir. */
import type { AuthUser } from '../types/api';

type PermissionUser = Pick<AuthUser, 'roles' | 'managedDepartmentIds' | 'managedFacultyIds'> & Partial<Pick<AuthUser, 'managedDepartmentNames'>>;
type MaybeUser = PermissionUser | null | undefined;

function hasRole(user: MaybeUser, role: string): boolean {
  return Boolean(user?.roles.includes(role));
}

export function isSystemAdmin(user: MaybeUser): boolean {
  return hasRole(user, 'SystemAdmin');
}

export function isDean(user: MaybeUser): boolean {
  return hasRole(user, 'Dean');
}

export function isDepartmentHead(user: MaybeUser): boolean {
  return hasRole(user, 'DepartmentHead');
}

export function isStaff(user: MaybeUser): boolean {
  return hasRole(user, 'Instructor');
}

export function canAccessManagement(user: MaybeUser): boolean {
  return isDean(user) || isDepartmentHead(user);
}

export function canManageFaculty(user: MaybeUser): boolean {
  return isDean(user);
}

export function canCreateCourse(user: MaybeUser, department: { id: string }): boolean {
  if (!user) return false;
  return isDepartmentHead(user) && user.managedDepartmentIds.includes(department.id);
}

function shortDepartmentName(name: string): string {
  return name.replace('Mühendisliği', 'Müh.');
}

export function roleBadge(user: MaybeUser): string {
  if (!user) return '';
  const parts: string[] = [];
  if (isSystemAdmin(user)) parts.push('Sistem Yöneticisi');
  if (isDean(user)) parts.push('Dekan');
  if (isDepartmentHead(user)) {
    const names = (user.managedDepartmentNames ?? []).map(shortDepartmentName);
    parts.push(names.length > 0 ? `Bölüm Başkanı – ${names.join(', ')}` : 'Bölüm Başkanı');
  }
  if (isStaff(user)) parts.push('Öğretim Elemanı');
  return parts.length > 0 ? parts.join(' + ') : 'Rolsüz';
}

export interface NavLinkItem { to: string; label: string; }

export function navLinksFor(user: MaybeUser): NavLinkItem[] {
  if (isSystemAdmin(user)) {
    return [
      { to: '/sistem/kullanicilar', label: 'Kullanıcılar' },
      { to: '/sistem/ayarlar', label: 'Teknik Ayarlar' },
      { to: '/sistem/loglar', label: 'Sistem Logları' },
    ];
  }
  const links: NavLinkItem[] = [{ to: '/dashboard', label: isStaff(user) && !canAccessManagement(user) ? 'Derslerim' : 'Ders Panosu' }, { to: '/soru-bankasi', label: 'Soru Bankası' }];
  if (canAccessManagement(user)) {
    links.push({ to: '/bolum-degerlendirmesi', label: 'Bölüm Değerlendirmesi' }, { to: '/raporlar', label: 'Kurum Raporları' }, { to: '/yonetim', label: 'Yönetim Paneli' });
  } else {
    links.push({ to: '/islem-kayitlari', label: 'İşlem Kayıtlarım' });
  }
  return links;
}
