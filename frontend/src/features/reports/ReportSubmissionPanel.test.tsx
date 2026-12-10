/* M11: gönder / geri çek düğmelerini, onay penceresini, durum rozetini ve revizyon notunu doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as reportSubmissionApi from '../../services/reportSubmissionApi';
import type { Course, ReportSubmission } from '../../types/api';
import { ReportSubmissionPanel, SUBMIT_LOCK_WARNING } from './ReportSubmissionPanel';

vi.mock('../../services/reportSubmissionApi', () => ({
  getReportSubmission: vi.fn(),
  submitReport: vi.fn(),
  withdrawReport: vi.fn(),
  requestReportRevision: vi.fn(),
  acceptReport: vi.fn(),
  getPendingReviewCount: vi.fn(),
}));

function course(overrides: Partial<Course> = {}): Course {
  return {
    id: 'c1', code: 'BM-201', name: 'Ayrık Matematik', academicYearId: 'y1', academicYear: '2025-2026', instructorCount: 1, examCount: 2,
    termEvaluationAvailable: true, departmentId: 'd1', department: 'Bilgisayar', termId: 't1', term: '2025-2026 Güz', termSeason: 'Fall',
    catalogCourseId: 'cc1', outcomeSetVersionId: null, canEdit: true, canManageStaff: true, canManageResponsibles: false,
    reportStatus: 'Draft', canSubmitReport: true, canWithdrawReport: false, reportRevisionNote: null, reportSubmittedAt: null, reportLocked: false,
    ...overrides,
  };
}

const submission: ReportSubmission = {
  courseId: 'c1', status: 'Submitted', submittedAt: '2026-12-01T10:00:00Z', submittedByName: 'Hoca', revisionNote: null,
  canSubmit: false, canWithdraw: true, canReview: false,
  includedReports: ['Dönem Değerlendirmesi', 'Vize sınav analizi', 'Final sınav analizi'], history: [],
};

function renderPanel(target: Course) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(<QueryClientProvider client={client}><ReportSubmissionPanel course={target} /></QueryClientProvider>);
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(reportSubmissionApi.getReportSubmission).mockResolvedValue(submission);
  vi.mocked(reportSubmissionApi.submitReport).mockResolvedValue(submission);
  vi.mocked(reportSubmissionApi.withdrawReport).mockResolvedValue({ ...submission, status: 'Draft' });
});

describe('ReportSubmissionPanel', () => {
  it('M11_DraftShowsBadgeAndSubmitButtonOnly', () => {
    renderPanel(course());
    expect(screen.getByTestId('report-status')).toHaveTextContent('Taslak');
    expect(screen.getByRole('button', { name: 'Bölüm Başkanlığına Gönder' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Geri Çek' })).not.toBeInTheDocument();
  });

  it('M11_ConfirmDialogListsReportsAndLockWarningBeforeSubmitting', async () => {
    const user = userEvent.setup();
    renderPanel(course());

    await user.click(screen.getByRole('button', { name: 'Bölüm Başkanlığına Gönder' }));

    const list = await screen.findByRole('list', { name: 'Gönderilecek raporlar' });
    expect(await within(list).findByText('Vize sınav analizi')).toBeInTheDocument();
    expect(within(list).getByText('Dönem Değerlendirmesi')).toBeInTheDocument();
    expect(screen.getByText(SUBMIT_LOCK_WARNING)).toBeInTheDocument();
    expect(reportSubmissionApi.submitReport).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'Gönder' }));

    expect(reportSubmissionApi.submitReport).toHaveBeenCalledWith('c1');
  });

  it('M11_SubmitErrorIsShownInsideTheDialog', async () => {
    const user = userEvent.setup();
    vi.mocked(reportSubmissionApi.submitReport).mockRejectedValue(new Error('Dönem değerlendirmesi henüz hazır değil; rapor gönderilemez. Eksik bileşenler: Final.'));
    renderPanel(course());

    await user.click(screen.getByRole('button', { name: 'Bölüm Başkanlığına Gönder' }));
    await user.click(await screen.findByRole('button', { name: 'Gönder' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Eksik bileşenler: Final.');
  });

  it('M11_SubmittedShowsWithdrawButtonAndNoSubmitButton', async () => {
    const user = userEvent.setup();
    renderPanel(course({ reportStatus: 'Submitted', canSubmitReport: false, canWithdrawReport: true, reportSubmittedAt: '2026-12-01T10:00:00Z' }));

    expect(screen.getByTestId('report-status')).toHaveTextContent('Gönderildi');
    expect(screen.queryByRole('button', { name: 'Bölüm Başkanlığına Gönder' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Geri Çek' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Geri Çek' }));

    expect(reportSubmissionApi.withdrawReport).toHaveBeenCalledWith('c1');
  });

  it('M11_RevisionNoteIsShownInYellowBoxAndResubmitIsPossible', () => {
    renderPanel(course({ reportStatus: 'RevisionRequested', reportRevisionNote: 'Sonuçları açıklayın', canSubmitReport: true }));

    expect(screen.getByTestId('report-status')).toHaveTextContent('Revizyon İstendi');
    expect(screen.getByTestId('revision-note')).toHaveTextContent('Sonuçları açıklayın');
    expect(screen.getByTestId('revision-note').className).toContain('amber');
    expect(screen.getByRole('button', { name: 'Bölüm Başkanlığına Gönder' })).toBeInTheDocument();
  });

  it('M11_AssistantOrManagerSeesBadgeWithoutButtons', () => {
    renderPanel(course({ canSubmitReport: false, canWithdrawReport: false, reportStatus: 'Accepted' }));

    expect(screen.getByTestId('report-status')).toHaveTextContent('Kabul Edildi');
    expect(screen.queryByRole('button')).not.toBeInTheDocument();
  });
});
