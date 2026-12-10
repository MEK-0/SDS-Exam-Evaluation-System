/* Yetki yardımcılarının roles[] ve kapsam alanlarından türediğini doğrular. */
import { describe, expect, it } from 'vitest';
import { DEPARTMENT_ID, FACULTY_ID, OTHER_DEPARTMENT_ID, dean, head, instructor, makeUser, systemAdmin } from '../test/authUsers';
import { homePathFor } from './homePath';
import { canAccessManagement, canCreateCourse, canManageFaculty, isStaff, navLinksFor, roleBadge } from './permissions';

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
    expect(canCreateCourse(dean(), ownDepartment)).toBe(false);
    expect(canCreateCourse(dean(), otherDepartment)).toBe(false);
    expect(canCreateCourse(dean(), foreignDepartment)).toBe(false);
    expect(canCreateCourse(head(), ownDepartment)).toBe(true);
    expect(canCreateCourse(head(), otherDepartment)).toBe(false);
    expect(canCreateCourse(instructor(), ownDepartment)).toBe(false);
  });

  it('K27_RoleBadgeTexts', () => {
    expect(roleBadge(dean())).toBe('Dekan');
    expect(roleBadge(head())).toBe('Bölüm Başkanı');
    expect(roleBadge(head({ managedDepartmentNames: ['Bilgisayar Mühendisliği'] }))).toBe('Bölüm Başkanı – Bilgisayar Müh.');
    expect(roleBadge(systemAdmin())).toBe('Sistem Yöneticisi');
    expect(roleBadge(instructor())).toBe('Öğretim Elemanı');
    expect(roleBadge(dean({ roles: ['Dean', 'Instructor'] }))).toBe('Dekan + Öğretim Elemanı');
    expect(roleBadge(makeUser())).toBe('Rolsüz');
  });

  it('R5_3_ManagementOnlyUserRedirectedToManagementPanel', () => {
    expect(homePathFor(dean())).toBe('/yonetim');
    expect(homePathFor(head())).toBe('/yonetim');
    expect(homePathFor(systemAdmin())).toBe('/sistem/kullanicilar');
  });

  it('R5_3_ManagementUserWhoIsStaffGoesToDashboard', () => {
    expect(homePathFor(dean({ roles: ['Dean', 'Instructor'] }))).toBe('/dashboard');
    expect(homePathFor(instructor())).toBe('/dashboard');
  });

  it('ROL_MenuFollowsRole', () => {
    const labels = (user: Parameters<typeof navLinksFor>[0]) => navLinksFor(user).map(link => link.label);
    expect(labels(systemAdmin())).toEqual(['Kullanıcılar', 'Teknik Ayarlar', 'Sistem Logları']);
    expect(labels(dean())).toEqual(['Ders Panosu', 'Soru Bankası', 'Bölüm Değerlendirmesi', 'Kurum Raporları', 'Yönetim Paneli']);
    expect(labels(instructor())).toEqual(['Derslerim', 'Soru Bankası', 'İşlem Kayıtlarım']);
  });
});
