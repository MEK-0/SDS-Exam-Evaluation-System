/* Bölüm Değerlendirmesi ekranının tablo durumlarını, bölüm seçicisini ve PDF/ZIP indirmelerini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { authStore } from '../../services/authStore';
import * as organizationApi from '../../services/organizationApi';
import * as reportApi from '../../services/reportApi';
import { dean, head } from '../../test/authUsers';
import type { AuthUser, DepartmentEvaluation, Organization } from '../../types/api';
import { downloadBlob } from '../exams/downloadBlob';
import { DepartmentEvaluationPage } from './DepartmentEvaluationPage';

vi.mock('../../services/reportApi', () => ({ getDepartmentEvaluation: vi.fn(), downloadDepartmentEvaluation: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));

const organization: Organization = {
  faculties: [{
    id: 'f1',
    name: 'Teknoloji',
    deans: [],
    departments: [
      { id: 'd1', facultyId: 'f1', name: 'Bilgisayar', heads: [] },
      { id: 'd2', facultyId: 'f1', name: 'Elektronik', heads: [] },
    ],
    academicYears: [{
      id: 'y1',
      name: '2026-2027',
      isActive: true,
      terms: [{ id: 't1', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status: 'Open' }],
    }],
  }],
};

const evaluation: DepartmentEvaluation = {
  departmentId: 'd1',
  departmentName: 'Bilgisayar',
  termId: 't1',
  termName: '2026-2027 Güz',
  courses: [
    { courseId: 'c1', courseCode: 'DER101', courseName: 'Hazır Ders', instructors: ['Öğretim Elemanı Bir'], completedExamCount: 2, termEvaluationAvailable: true, isFrozen: false, weightedAverage: 68.5, successRate: 80, status: 'Tamamlandı', reportStatus: 'Submitted', submittedAt: '2026-12-01T10:00:00Z', canReview: true },
    { courseId: 'c2', courseCode: 'DER202', courseName: 'Eksik Ders', instructors: [], completedExamCount: 1, termEvaluationAvailable: false, isFrozen: false, weightedAverage: null, successRate: null, status: 'Eksik: Vize, Final', reportStatus: 'Draft', submittedAt: null, canReview: true },
  ],
};

function renderPage(user: AuthUser) {
  authStore.setSession('token', user);
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <DepartmentEvaluationPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(organizationApi.getOrganization).mockResolvedValue(organization);
  vi.mocked(reportApi.getDepartmentEvaluation).mockResolvedValue(evaluation);
  vi.mocked(reportApi.downloadDepartmentEvaluation).mockResolvedValue({ blob: new Blob(['x']), fileName: 'dosya.pdf' });
});

afterEach(() => authStore.clear());

describe('DepartmentEvaluationPage', () => {
  it('IP9_TableShowsReadyAndMissingCoursesWithMetrics', async () => {
    renderPage(head());
    const table = await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });
    const ready = within(table).getByText('DER101 — Hazır Ders').closest('tr')!;
    expect(within(ready).getByText('Öğretim Elemanı Bir')).toBeInTheDocument();
    expect(within(ready).getByText('Hazır')).toBeInTheDocument();
    expect(within(ready).getByText('68,5')).toBeInTheDocument();
    const missing = within(table).getByText('DER202 — Eksik Ders').closest('tr')!;
    expect(within(missing).getByText('Eksik: Vize, Final')).toBeInTheDocument();
    expect(within(missing).getByRole('button', { name: 'DER202 PDF indir' })).toBeDisabled();
    expect(within(ready).getByRole('link', { name: 'DER101 dönem değerlendirmesini görüntüle' })).toHaveAttribute('href', '/course/c1/term-analysis');
    expect(reportApi.getDepartmentEvaluation).toHaveBeenCalledWith('d1', 't1');
  });

  it('IP9_HeadHasNoDepartmentSelectorButDeanDoes', async () => {
    renderPage(head());
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });
    expect(screen.queryByLabelText('Bölüm')).not.toBeInTheDocument();
  });

  it('IP9_DeanSwitchesDepartmentAndReloadsList', async () => {
    const user = userEvent.setup();
    renderPage(dean({ managedFacultyIds: ['f1'] }));
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });
    await user.selectOptions(screen.getByLabelText('Bölüm'), 'd2');
    await waitFor(() => expect(reportApi.getDepartmentEvaluation).toHaveBeenCalledWith('d2', 't1'));
  });

  it('IP9_RowPdfAndZipDownloadsCallApiWithScope', async () => {
    const user = userEvent.setup();
    renderPage(head());
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });
    await user.click(screen.getByRole('button', { name: 'DER101 PDF indir' }));
    await waitFor(() => expect(reportApi.downloadDepartmentEvaluation).toHaveBeenCalledWith('d1', 't1', 'c1'));
    await waitFor(() => expect(downloadBlob).toHaveBeenCalledWith(expect.any(Blob), 'dosya.pdf'));
    await user.click(screen.getByRole('button', { name: /Tümünü İndir \(ZIP\)/ }));
    await waitFor(() => expect(reportApi.downloadDepartmentEvaluation).toHaveBeenCalledWith('d1', 't1', undefined));
  });

  it('IP9_ZipButtonDisabledWhenNoCourseIsReady', async () => {
    vi.mocked(reportApi.getDepartmentEvaluation).mockResolvedValue({ ...evaluation, courses: [evaluation.courses[1]] });
    renderPage(head());
    await screen.findByRole('table', { name: 'Bölüm dönem değerlendirmeleri' });
    expect(screen.getByRole('button', { name: /Tümünü İndir \(ZIP\)/ })).toBeDisabled();
  });

  it('IP9_ErrorOffersRetryAndEmptyDepartmentShowsEmptyState', async () => {
    vi.mocked(reportApi.getDepartmentEvaluation).mockRejectedValueOnce(new Error('Sunucuya ulaşılamadı.'));
    renderPage(head());
    expect(await screen.findByText('Sunucuya ulaşılamadı.')).toBeInTheDocument();
    vi.mocked(reportApi.getDepartmentEvaluation).mockResolvedValue({ ...evaluation, courses: [] });
    await userEvent.setup().click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByText('Ders yok')).toBeInTheDocument();
  });
});
