/* Rol bazlı görünürlük kararlarını ve rol rozeti metnini roles[] ile kapsam alanlarından türetir. */
import type { AuthUser } from '../types/api';

type PermissionUser = Pick<AuthUser, 'roles' | 'managedDepartmentIds' | 'managedFacultyIds'>;
type MaybeUser = PermissionUser | null | undefined;

function hasRole(user: MaybeUser, role: string): boolean {
  return Boolean(user?.roles.includes(role));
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

export function canCreateCourse(user: MaybeUser, department: { id: string; facultyId: string }): boolean {
  if (!user) return false;
  if (isDean(user) && user.managedFacultyIds.includes(department.facultyId)) return true;
  return isDepartmentHead(user) && user.managedDepartmentIds.includes(department.id);
}

export function roleBadge(user: MaybeUser): string {
  if (!user) return '';
  const parts: string[] = [];
  if (isDean(user)) parts.push('Dekanlık');
  if (isDepartmentHead(user)) parts.push('Bölüm Başkanı');
  if (isStaff(user)) parts.push('Öğretim Elemanı');
  return parts.length > 0 ? parts.join(' + ') : 'Rolsüz';
}

export function canManageCourseStaff(
  user: (PermissionUser & { id: string }) | null | undefined,
  course: { departmentId: string },
  staff: ReadonlyArray<{ userId: string; kind: string }>,
): boolean {
  if (!user) return false;
  if (isDean(user)) return true;
  if (user.managedDepartmentIds.includes(course.departmentId)) return true;
  return staff.some(member => member.userId === user.id && member.kind === 'Responsible');
}
