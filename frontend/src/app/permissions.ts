/* Rol bazlı görünürlük kararlarını ve rol rozeti metnini tek yerde toplar. */
const MANAGEMENT_ROLES: readonly string[] = ['Admin', 'AdminInstructor'];

export function isManagement(role: string | null | undefined): boolean {
  return role !== null && role !== undefined && MANAGEMENT_ROLES.includes(role);
}

export function roleBadge(role: string | null | undefined): string {
  if (role === 'Admin') return 'Admin';
  if (role === 'AdminInstructor') return 'Admin + Öğretim Üyesi';
  if (role === 'Instructor') return 'Öğretim Üyesi';
  return '';
}
