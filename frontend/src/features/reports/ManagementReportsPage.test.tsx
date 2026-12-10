// Bölüm ve fakülte raporu ekranının rol kapsamını, dönem seçimini ve indirmelerini sınar.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authStore } from '../../services/authStore';
import * as examApi from '../../services/examApi';
import * as organizationApi from '../../services/organizationApi';
import * as reportApi from '../../services/reportApi';
import { dean, head } from '../../test/authUsers';
import type { AuthUser, Organization, ReportTotals } from '../../types/api';
import { ManagementReportsPage } from './ManagementReportsPage';

vi.mock('../../services/reportApi', () => ({ getDepartmentReport: vi.fn(), getFacultyReport: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));
vi.mock('../../services/examApi', () => ({ downloadReport: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));

const organization: Organization = {
  faculties: [{
    id: 'f1',
    name: 'Teknoloji',
    deans: [],
    departments: [{ id: 'd1', facultyId: 'f1', name: 'Bilgisayar', heads: [] }],
    academicYears: [{
      id: 'y1',
      name: '2026-2027',
      isActive: true,
      terms: [
        { id: 't1', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status: 'Open' },
        { id: 't2', academicYearId: 'y1', academicYear: '2026-2027', season: 'Spring', status: 'Open' },
      ],
    }],
  }],
};

const totals: ReportTotals = { courseCount: 1, completedCourseCount: 0, studentCount: 30, participatingStudents: 28, average: 61.25, passedCount: 20, passRate: 71.43 };

function renderPage(user: AuthUser) {
  authStore.setSession('token', user);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <ManagementReportsPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization);
  vi.mocked(examApi.downloadReport).mockResolvedValue({ blob: new Blob(), fileName: 'rapor' });
  vi.mocked(reportApi.getDepartmentReport).mockResolvedValue({
    departmentId: 'd1', departmentName: 'Bilgisayar', facultyName: 'Teknoloji', termId: 't1', termName: '2026-2027 Güz', termStatus: 'Open', totals, submittedCourseCount: 1, totalCourseCount: 3,
    courses: [{
      courseId: 'c1', courseCode: 'BLM101', courseName: 'Programlama', studentCount: 30, participatingStudents: 28, average: 61.25,
      passedCount: 20, passRate: 71.43, isComplete: false, completionStatus: 'Eksik: Final', isFrozen: false, note: null,
    }],
  });
  vi.mocked(reportApi.getFacultyReport).mockResolvedValue({
    facultyId: 'f1', facultyName: 'Teknoloji', termId: 't1', termName: '2026-2027 Güz', termStatus: 'Open', totals, submittedCourseCount: 4, totalCourseCount: 9,
    departments: [{ departmentId: 'd1', departmentName: 'Bilgisayar', totals }],
  });
});

afterEach(() => authStore.clear());

describe('ManagementReportsPage', () => {
  it('Y5_29_DepartmentHeadSeesOnlyDepartmentReport', async () => {
    const user = userEvent.setup();
    renderPage(head());
    const table = await screen.findByRole('table', { name: 'Bölüm dersleri' });
    expect(within(table).getByRole('cell', { name: 'Eksik: Final' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: /Fakülte raporu/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Dönem'), 't2');
    expect(reportApi.getDepartmentReport).toHaveBeenLastCalledWith('d1', 't2');
    await user.click(await screen.findByRole('button', { name: 'PDF İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('department', 'd1', 'pdf', { termId: 't2' });
  });

  it('Y5_30_DeanSeesFacultyReport', async () => {
    const user = userEvent.setup();
    renderPage(dean());
    const table = await screen.findByRole('table', { name: 'Fakülte bölümleri' });
    expect(within(table).getByRole('cell', { name: '61,25' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Excel İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('faculty', 'f1', 'xlsx', { termId: 't1' });
  });

  it('M11_HeadersShowSubmittedCourseCounts', async () => {
    renderPage(head());
    expect(await screen.findByTestId('submitted-count')).toHaveTextContent('1/3 ders gönderildi');
  });

  it('M11_DeanHeaderShowsFacultySubmittedCount', async () => {
    renderPage(dean());
    expect(await screen.findByTestId('submitted-count')).toHaveTextContent('4/9 ders gönderildi');
  });

  it('Y5_30_ErrorShowsRetry', async () => {
    vi.mocked(reportApi.getFacultyReport).mockRejectedValue(new Error('Erişim yok.'));
    renderPage(dean());
    expect(await screen.findByRole('alert')).toHaveTextContent('Erişim yok.');
    expect(screen.getByRole('button', { name: 'Tekrar Dene' })).toBeInTheDocument();
  });
});
