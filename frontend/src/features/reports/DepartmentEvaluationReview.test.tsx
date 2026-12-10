/* M11: Bölüm Değerlendirmesi ekranında rapor durumu sütunu, durum filtresi ve Revizyon İste / Kabul Et işlemlerini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authStore } from '../../services/authStore';
import * as organizationApi from '../../services/organizationApi';
import * as reportApi from '../../services/reportApi';
import * as submissionApi from '../../services/reportSubmissionApi';
import { head } from '../../test/authUsers';
import type { CourseEvaluationLine, DepartmentEvaluation, Organization } from '../../types/api';
import { DepartmentEvaluationPage } from './DepartmentEvaluationPage';

vi.mock('../../services/reportApi', () => ({ getDepartmentEvaluation: vi.fn(), downloadDepartmentEvaluation: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));
vi.mock('../../services/reportSubmissionApi', () => ({ requestReportRevision: vi.fn(), acceptReport: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));

const organization: Organization = {
  faculties: [{
    id: 'f1', name: 'Teknoloji', deans: [],
    departments: [{ id: 'd1', facultyId: 'f1', name: 'Bilgisayar', heads: [] }],
    academicYears: [{ id: 'y1', name: '2026-2027', isActive: true, terms: [{ id: 't1', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status: 'Open' }] }],
  }],
};

function line(id: string, code: string, reportStatus: CourseEvaluationLine['reportStatus']): CourseEvaluationLine {
  return {
    courseId: id, courseCode: code, courseName: `Ders ${code}`, instructors: [], completedExamCount: 2, termEvaluationAvailable: true,
    isFrozen: false, weightedAverage: 70, successRate: 80, status: 'Tamamlandı', reportStatus,
    submittedAt: reportStatus === 'Draft' ? null : '2026-12-01T10:00:00Z', canReview: true,
  };
}

const evaluation: DepartmentEvaluation = {
  departmentId: 'd1', departmentName: 'Bilgisayar', termId: 't1', termName: '2026-2027 Güz',
  courses: [line('c1', 'DRF101', 'Draft'), line('c2', 'SUB202', 'Submitted'), line('c3', 'REV303', 'RevisionRequested'), line('c4', 'ACC404', 'Accepted')],
};

function renderPage(path = '/') {
  authStore.setSession('token', head());
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(<QueryClientProvider client={client}><MemoryRouter initialEntries={[path]}><DepartmentEvaluationPage /></MemoryRouter></QueryClientProvider>);
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization);
  vi.mocked(reportApi.getDepartmentEvaluation).mockResolvedValue(evaluation);
});
afterEach(() => authStore.clear());

describe('DepartmentEvaluationPage rapor durumu', () => {
  it('M11_StatusColumnShowsAllFourStatusesAndOnlySentRowsCanBeOpened', async () => {
    renderPage();
    const table = await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });
    const row = (code: string) => within(table).getByText(`${code} — Ders ${code}`).closest('tr')!;

    expect(within(row('DRF101')).getByTestId('report-status')).toHaveTextContent('Taslak');
    expect(within(row('SUB202')).getByTestId('report-status')).toHaveTextContent('Gönderildi');
    expect(within(row('SUB202')).getByText(/\(\d{2}\.\d{2}\.\d{4}\)/)).toBeInTheDocument();
    expect(within(row('REV303')).getByTestId('report-status')).toHaveTextContent('Revizyon İstendi');
    expect(within(row('ACC404')).getByTestId('report-status')).toHaveTextContent('Kabul Edildi');

    expect(within(row('DRF101')).queryByRole('link', { name: /görüntüle/ })).not.toBeInTheDocument();
    expect(within(row('DRF101')).getByRole('button', { name: 'DRF101 PDF indir' })).toBeDisabled();
    expect(within(row('REV303')).getByRole('button', { name: 'REV303 PDF indir' })).toBeDisabled();
    expect(within(row('SUB202')).getByRole('link', { name: /görüntüle/ })).toBeInTheDocument();
    expect(within(row('ACC404')).getByRole('button', { name: 'ACC404 PDF indir' })).toBeEnabled();
  });

  it('M11_StatusFilterFromQueryStringShowsOnlySubmittedCourses', async () => {
    renderPage('/?durum=Submitted');
    const table = await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });

    expect(within(table).getByText('SUB202 — Ders SUB202')).toBeInTheDocument();
    expect(within(table).queryByText('DRF101 — Ders DRF101')).not.toBeInTheDocument();
    expect(within(table).queryByText('ACC404 — Ders ACC404')).not.toBeInTheDocument();
  });

  it('M11_ReviewButtonsDependOnStatus', async () => {
    renderPage();
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });

    expect(screen.getByRole('button', { name: 'SUB202 kabul et' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'SUB202 revizyon iste' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'ACC404 kabul et' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'ACC404 revizyon iste' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'DRF101 kabul et' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'DRF101 revizyon iste' })).not.toBeInTheDocument();
  });

  it('M11_RevisionRequiresReasonThenCallsApi', async () => {
    const user = userEvent.setup();
    vi.mocked(submissionApi.requestReportRevision).mockResolvedValue({} as never);
    renderPage();
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });

    await user.click(screen.getByRole('button', { name: 'SUB202 revizyon iste' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Revizyon İste' }));
    expect(await within(dialog).findByText('Revizyon için gerekçe girilmelidir.')).toBeInTheDocument();
    expect(submissionApi.requestReportRevision).not.toHaveBeenCalled();

    await user.type(within(dialog).getByLabelText('Revizyon gerekçesi'), 'Sonuçları açıklayın');
    await user.click(within(dialog).getByRole('button', { name: 'Revizyon İste' }));
    await waitFor(() => expect(submissionApi.requestReportRevision).toHaveBeenCalledWith('c2', 'Sonuçları açıklayın'));
  });

  it('M11_AcceptCallsApi', async () => {
    const user = userEvent.setup();
    vi.mocked(submissionApi.acceptReport).mockResolvedValue({} as never);
    renderPage();
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });

    await user.click(screen.getByRole('button', { name: 'SUB202 kabul et' }));

    await waitFor(() => expect(submissionApi.acceptReport).toHaveBeenCalledWith('c2'));
  });
});
