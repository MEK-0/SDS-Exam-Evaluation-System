/* M11: yönetim kullanıcısı taslak durumundaki derse girince kartlar yerine bilgi kutusunu görür; gönderilmişse kartlar açılır. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as courseApi from '../../services/courseApi';
import * as examApi from '../../services/examApi';
import type { Course } from '../../types/api';
import { CoursePage } from './CoursePage';

vi.mock('../../services/courseApi', () => ({ getCourse: vi.fn(), getCourseStaff: vi.fn(), addAssistant: vi.fn(), removeAssistant: vi.fn(), getAssessmentPlan: vi.fn() }));
vi.mock('../../services/examApi', () => ({ getExams: vi.fn(), createExam: vi.fn() }));
vi.mock('../../services/reportSubmissionApi', () => ({ getReportSubmission: vi.fn(), submitReport: vi.fn(), withdrawReport: vi.fn() }));

function course(overrides: Partial<Course>): Course {
  return {
    id: 'c1', code: 'BM-201', name: 'Ayrık Matematik', academicYearId: 'y1', academicYear: '2025-2026', instructorCount: 1, examCount: 2,
    termEvaluationAvailable: true, departmentId: 'd1', department: 'Bilgisayar', termId: 't1', term: '2025-2026 Güz', termSeason: 'Fall',
    catalogCourseId: 'cc1', outcomeSetVersionId: null, canEdit: false, canManageStaff: false, canManageResponsibles: false,
    reportStatus: 'Draft', canSubmitReport: false, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false,
    ...overrides,
  };
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1']}>
        <Routes><Route path="/course/:courseId" element={<CoursePage />} /></Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(courseApi.getCourseStaff).mockResolvedValue([]);
  vi.mocked(examApi.getExams).mockResolvedValue([]);
});

describe('CoursePage rapor görünürlüğü', () => {
  it('M11_ManagementSeesInfoBoxInsteadOfCardsWhenReportIsDraft', async () => {
    vi.mocked(courseApi.getCourse).mockResolvedValue(course({ reportStatus: 'Draft' }));
    renderPage();

    expect(await screen.findByTestId('report-not-submitted')).toHaveTextContent('Bu dersin raporu henüz bölüm başkanlığına gönderilmedi.');
    expect(screen.getByTestId('report-status')).toHaveTextContent('Taslak');
    expect(screen.queryByText('Dönem Değerlendirme')).not.toBeInTheDocument();
    expect(screen.queryByRole('navigation', { name: 'Ders raporları' })).not.toBeInTheDocument();
  });

  it('M11_ManagementSeesInfoBoxAgainAfterRevisionRequest', async () => {
    vi.mocked(courseApi.getCourse).mockResolvedValue(course({ reportStatus: 'RevisionRequested' }));
    renderPage();

    expect(await screen.findByTestId('report-not-submitted')).toBeInTheDocument();
    expect(screen.getByTestId('report-status')).toHaveTextContent('Revizyon İstendi');
  });

  it('M11_ManagementSeesCardsOnceReportIsSubmitted', async () => {
    vi.mocked(courseApi.getCourse).mockResolvedValue(course({ reportStatus: 'Submitted' }));
    renderPage();

    expect(await screen.findByText('Dönem Değerlendirme')).toBeInTheDocument();
    expect(screen.getByRole('navigation', { name: 'Ders raporları' })).toBeInTheDocument();
    expect(screen.queryByTestId('report-not-submitted')).not.toBeInTheDocument();
    expect(screen.getByTestId('report-status')).toHaveTextContent('Gönderildi');
  });

  it('M11_StaffKeepsCardsInDraft', async () => {
    vi.mocked(courseApi.getCourse).mockResolvedValue(course({ canEdit: true, canManageStaff: true, canSubmitReport: true }));
    renderPage();

    expect(await screen.findByText('Dönem Değerlendirme')).toBeInTheDocument();
    expect(screen.queryByTestId('report-not-submitted')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Bölüm Başkanlığına Gönder' })).toBeInTheDocument();
  });
});
