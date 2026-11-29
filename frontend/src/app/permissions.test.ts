/* Yetki yardımcılarının roles[] ve kapsam alanlarından türediğini doğrular. */
import { describe, expect, it } from 'vitest';
import { DEPARTMENT_ID, FACULTY_ID, OTHER_DEPARTMENT_ID, dean, head, instructor, makeUser } from '../test/authUsers';
import { homePathFor } from './homePath';
import { canAccessManagement, canCreateCourse, canManageCourseStaff, canManageFaculty, isStaff, roleBadge } from './permissions';

const ownDepartment = { id: DEPARTMENT_ID, facultyId: FACULTY_ID };
const otherDepartment = { id: OTHER_DEPARTMENT_ID, facultyId: FACULTY_ID };
const foreignDepartment = { id: 'x', facultyId: 'other-faculty' };

describe('permissions', () => {
  it('K27_PermissionsDeriveFromRoles', () => {
    expect(canAccessManagement(dean())).toBe(true);
    expect(canManageFaculty(dean())).toBe(true);
    expect(canAccessManagement(head())).toBe(true);
    expect(canManageFaculty(head())).toBe(false);
    expect(canAccessManagement(instructor())).toBe(false);
    expect(isStaff(instructor())).toBe(true);
    expect(isStaff(dean())).toBe(false);
    expect(canAccessManagement(makeUser())).toBe(false);
  });

  it('K27_CourseCreationFollowsManagedScopes', () => {
    expect(canCreateCourse(dean(), ownDepartment)).toBe(true);
    expect(canCreateCourse(dean(), otherDepartment)).toBe(true);
    expect(canCreateCourse(dean(), foreignDepartment)).toBe(false);
    expect(canCreateCourse(head(), ownDepartment)).toBe(true);
    expect(canCreateCourse(head(), otherDepartment)).toBe(false);
    expect(canCreateCourse(instructor(), ownDepartment)).toBe(false);
  });

  it('K27_RoleBadgeTexts', () => {
    expect(roleBadge(dean())).toBe('Dekanlık');
    expect(roleBadge(head())).toBe('Bölüm Başkanı');
    expect(roleBadge(instructor())).toBe('Öğretim Elemanı');
    expect(roleBadge(dean({ roles: ['Dean', 'Instructor'] }))).toBe('Dekanlık + Öğretim Elemanı');
    expect(roleBadge(makeUser())).toBe('Rolsüz');
  });

  it('R5_3_ManagementOnlyUserRedirectedToManagementPanel', () => {
    expect(homePathFor(dean())).toBe('/yonetim');
    expect(homePathFor(head())).toBe('/yonetim');
  });

  it('R5_3_ManagementUserWhoIsStaffGoesToDashboard', () => {
    expect(homePathFor(dean({ roles: ['Dean', 'Instructor'] }))).toBe('/dashboard');
    expect(homePathFor(instructor())).toBe('/dashboard');
  });

  it('Y2_25_StaffManagementFollowsResponsibleOrScope', () => {
    const staff = [{ userId: 'u1', kind: 'Responsible' }, { userId: 'u9', kind: 'Assistant' }];
    const course = { departmentId: DEPARTMENT_ID };
    expect(canManageCourseStaff(instructor(), course, staff)).toBe(true);
    expect(canManageCourseStaff(instructor({ id: 'u9' }), course, staff)).toBe(false);
    expect(canManageCourseStaff(head(), course, [])).toBe(true);
    expect(canManageCourseStaff(head(), { departmentId: OTHER_DEPARTMENT_ID }, [])).toBe(false);
  });
});
