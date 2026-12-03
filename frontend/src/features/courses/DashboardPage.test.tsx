/* Ders panosunda yıl filtresi ve Yeni Ders Ekle görünürlüğünü (K21, R6-1) doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import { authStore } from '../../services/authStore';
import * as organizationApi from '../../services/organizationApi';
import { DEPARTMENT_ID, FACULTY_ID, OTHER_DEPARTMENT_ID, dean, head, instructor } from '../../test/authUsers';
import type { AuthUser, Course, Organization } from '../../types/api';
import { DashboardPage } from './DashboardPage';

vi.mock('../../services/courseApi', () => ({ getCourses: vi.fn(), getAcademicYears: vi.fn(), createCourse: vi.fn(), assignInstructor: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));
vi.mock('../../services/catalogApi', () => ({ getCatalogCourses: vi.fn().mockResolvedValue([]) }));
vi.mock('../../services/adminApi', () => ({ getManagedUsers: vi.fn().mockResolvedValue([]) }));

function course(id: string, code: string, name: string, yearId: string): Course {
  return { id, code, name, academicYearId: yearId, academicYear: yearId, instructorCount: 1, examCount: 0, termEvaluationAvailable: false, departmentId: DEPARTMENT_ID, department: 'Bilgisayar', termId: `t-${yearId}`, term: `${yearId} Güz`, termSeason: 'Fall', catalogCourseId: 'cc1', outcomeSetVersionId: null };
}

const organization: Organization = {
  faculties: [{
    id: FACULTY_ID,
    name: 'Teknoloji Fakültesi',
    deans: [],
    academicYears: [],
    departments: [
      { id: DEPARTMENT_ID, facultyId: FACULTY_ID, name: 'Bilgisayar', heads: [] },
      { id: OTHER_DEPARTMENT_ID, facultyId: FACULTY_ID, name: 'Elektrik', heads: [] },
    ],
  }],
};

function renderPage(user: AuthUser) {
  authStore.setSession('t', user);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={client}><MemoryRouter><DashboardPage /></MemoryRouter></QueryClientProvider>);
}

describe('DashboardPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization);
    vi.mocked(courseApi.getAcademicYears).mockResolvedValue([{ id: 'y1', name: '2025-2026', isActive: false }, { id: 'y2', name: '2026-2027', isActive: true }]);
    vi.mocked(courseApi.getCourses).mockResolvedValue([course('c1', 'BIL301', 'Veri Yapıları', 'y2'), course('c2', 'MAT101', 'Analiz', 'y1')]);
  });

  it('K21_NewCourseButtonHiddenForInstructor', async () => {
    renderPage(instructor());
    await screen.findByText('BIL301');
    expect(screen.queryByText('Yeni Ders Ekle')).not.toBeInTheDocument();
  });

  it('K21_NewCourseButtonVisibleForManagement', async () => {
    renderPage(dean({ roles: ['Dean', 'Instructor'] }));
    await screen.findByText('BIL301');
    expect(screen.getByText('Yeni Ders Ekle')).toBeInTheDocument();
  });

  it('R6_1_YearSelectorFiltersCourses', async () => {
    renderPage(instructor());
    await screen.findByText('BIL301');
    expect(screen.queryByText('MAT101')).not.toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('Akademik Yıl:'), 'y1');
    expect(screen.getByText('MAT101')).toBeInTheDocument();
    expect(screen.queryByText('BIL301')).not.toBeInTheDocument();
  });

  it('K21_DepartmentHeadSeesNewCourseOnlyForOwnDepartment', async () => {
    const user = userEvent.setup();
    renderPage(head());
    await screen.findByText('BIL301');
    await user.click(await screen.findByText('Yeni Ders Ekle'));
    const options = within(await screen.findByRole('dialog')).getAllByRole('option').map(option => option.textContent);
    expect(options).toContain('Bilgisayar');
    expect(options).not.toContain('Elektrik');
  });

  it('K21_DeanSeesNewCourseForAllDepartments', async () => {
    const user = userEvent.setup();
    renderPage(dean());
    await screen.findByText('BIL301');
    await user.click(await screen.findByText('Yeni Ders Ekle'));
    const options = within(await screen.findByRole('dialog')).getAllByRole('option').map(option => option.textContent);
    expect(options).toEqual(expect.arrayContaining(['Bilgisayar', 'Elektrik']));
  });

  it('K21_YearSelectorIsFollowedByTermSelector', async () => {
    const user = userEvent.setup();
    renderPage(instructor());
    await screen.findByText('BIL301');
    expect(screen.getByText('Bilgisayar · y2 Güz')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Dönem:'), 't-y2');
    expect(screen.getByText('BIL301')).toBeInTheDocument();
  });
});
