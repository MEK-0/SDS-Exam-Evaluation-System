// Testlerde oturum kullanıcısı üretmek için roles[] ve kapsam alanlı yardımcılar sağlar.
import type { AuthUser } from '../types/api';

export const FACULTY_ID = 'f1';
export const DEPARTMENT_ID = 'd1';
export const OTHER_DEPARTMENT_ID = 'd2';

export function makeUser(overrides: Partial<AuthUser> = {}): AuthUser {
  return {
    id: 'u1',
    username: 'u@selcuk.edu.tr',
    displayName: 'Test Kullanıcı',
    roles: [],
    departmentId: DEPARTMENT_ID,
    managedDepartmentIds: [],
    managedFacultyIds: [],
    mustChangePassword: false,
    ...overrides,
  };
}

export const dean = (overrides: Partial<AuthUser> = {}) => makeUser({ roles: ['Dean'], managedFacultyIds: [FACULTY_ID], managedDepartmentIds: [DEPARTMENT_ID, OTHER_DEPARTMENT_ID], ...overrides });
export const head = (overrides: Partial<AuthUser> = {}) => makeUser({ roles: ['DepartmentHead'], managedDepartmentIds: [DEPARTMENT_ID], ...overrides });
export const systemAdmin = (overrides: Partial<AuthUser> = {}) => makeUser({ roles: ['SystemAdmin'], departmentId: null, ...overrides });
export const instructor = (overrides: Partial<AuthUser> = {}) => makeUser({ roles: ['Instructor'], ...overrides });
