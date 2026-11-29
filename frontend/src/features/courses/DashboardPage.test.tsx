/* Ders panosunda yıl filtresi ve Yeni Ders Ekle görünürlüğünü (K21, R6-1) doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import { authStore } from '../../services/authStore';
import type { Course } from '../../types/api';
import { DashboardPage } from './DashboardPage';

vi.mock('../../services/courseApi', () => ({ getCourses: vi.fn(), getAcademicYears: vi.fn(), createCourse: vi.fn(), assignInstructor: vi.fn() }));
vi.mock('../../services/adminApi', () => ({ getManagedUsers: vi.fn().mockResolvedValue([]) }));

function course(id: string, code: string, name: string, yearId: string): Course {
  return { id, code, name, academicYearId: yearId, academicYear: yearId, instructorCount: 1, examCount: 0, termEvaluationAvailable: false };
}

function renderPage(role: string) {
  authStore.setSession('t', { id: 'u1', username: 'a@b.c', displayName: 'Test Kullanıcı', role, mustChangePassword: false });
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(<QueryClientProvider client={client}><MemoryRouter><DashboardPage /></MemoryRouter></QueryClientProvider>);
}

describe('DashboardPage', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.mocked(courseApi.getAcademicYears).mockResolvedValue([{ id: 'y1', name: '2025-2026', isActive: false }, { id: 'y2', name: '2026-2027', isActive: true }]);
    vi.mocked(courseApi.getCourses).mockResolvedValue([course('c1', 'BIL301', 'Veri Yapıları', 'y2'), course('c2', 'MAT101', 'Analiz', 'y1')]);
  });

  it('K21_NewCourseButtonHiddenForInstructor', async () => {
    renderPage('Instructor');
    await screen.findByText('BIL301');
    expect(screen.queryByText('Yeni Ders Ekle')).not.toBeInTheDocument();
  });

  it('K21_NewCourseButtonVisibleForManagement', async () => {
    renderPage('AdminInstructor');
    await screen.findByText('BIL301');
    expect(screen.getByText('Yeni Ders Ekle')).toBeInTheDocument();
  });

  it('R6_1_YearSelectorFiltersCourses', async () => {
    renderPage('Instructor');
    await screen.findByText('BIL301');
    expect(screen.queryByText('MAT101')).not.toBeInTheDocument();
    await userEvent.selectOptions(screen.getByLabelText('Akademik Yıl:'), 'y1');
    expect(screen.getByText('MAT101')).toBeInTheDocument();
    expect(screen.queryByText('BIL301')).not.toBeInTheDocument();
  });
});
