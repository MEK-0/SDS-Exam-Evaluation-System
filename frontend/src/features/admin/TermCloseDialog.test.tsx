// Dönem kapanış penceresinde eksik derslerin listelenmesini ve açık onay zorunluluğunu doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../services/apiError';
import * as organizationApi from '../../services/organizationApi';
import type { TermClosePreview } from '../../types/api';
import { TermCloseDialog } from './TermCloseDialog';

vi.mock('../../services/organizationApi', () => ({ getClosePreview: vi.fn(), changeTermStatus: vi.fn() }));

const incomplete: TermClosePreview = {
  termId: 't1',
  incompleteCourses: [{ courseId: 'c1', code: 'BLM101', name: 'Programlama', departmentName: 'Bilgisayar Mühendisliği', missingComponents: ['Final'], missingComponentNames: ['Final'], studentCount: 0 }],
  unsubmittedCourses: [],
};

const onClose = vi.fn();

function renderDialog() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <TermCloseDialog termId="t1" status="Closed" termLabel="2026-2027 Güz" onClose={onClose} />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(organizationApi.changeTermStatus).mockResolvedValue({ id: 't1', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status: 'Closed' });
});

describe('TermCloseDialog', () => {
  it('K43_CloseWithIncompleteCourseNeedsConfirmation', async () => {
    const user = userEvent.setup();
    vi.mocked(organizationApi.getClosePreview).mockResolvedValue(incomplete);
    renderDialog();
    expect(await screen.findByText('BLM101 · Programlama')).toBeInTheDocument();
    expect(screen.getByText('Eksik bileşenler: Final')).toBeInTheDocument();
    const submit = screen.getByRole('button', { name: 'Dönemi Kapat' });
    expect(submit).toBeDisabled();
    await user.click(screen.getByRole('checkbox'));
    await user.click(submit);
    expect(organizationApi.changeTermStatus).toHaveBeenCalledWith('t1', 'Closed', true);
    expect(onClose).toHaveBeenCalled();
  });

  it('K43_CompleteTermClosesWithoutConfirmationFlag', async () => {
    const user = userEvent.setup();
    vi.mocked(organizationApi.getClosePreview).mockResolvedValue({ termId: 't1', incompleteCourses: [], unsubmittedCourses: [] });
    renderDialog();
    expect(await screen.findByText('Eksik bileşeni olan ders yok.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Dönemi Kapat' }));
    expect(organizationApi.changeTermStatus).toHaveBeenCalledWith('t1', 'Closed', false);
  });

  it('K43_ConflictReloadsListAndAsksAgain', async () => {
    const user = userEvent.setup();
    vi.mocked(organizationApi.getClosePreview)
      .mockResolvedValueOnce({ termId: 't1', incompleteCourses: [], unsubmittedCourses: [] })
      .mockResolvedValue(incomplete);
    vi.mocked(organizationApi.changeTermStatus).mockRejectedValue(new ApiError('1 dersin değerlendirme bileşenleri eksik.', [], 409, incomplete));
    renderDialog();
    await screen.findByText('Eksik bileşeni olan ders yok.');
    await user.click(screen.getByRole('button', { name: 'Dönemi Kapat' }));
    expect(await screen.findByText('1 dersin değerlendirme bileşenleri eksik.')).toBeInTheDocument();
    expect(await screen.findByText('BLM101 · Programlama')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Dönemi Kapat' })).toBeDisabled();
    expect(onClose).not.toHaveBeenCalled();
  });

  it('M11_UnsubmittedCoursesAreListedButDoNotBlockClosing', async () => {
    const user = userEvent.setup();
    vi.mocked(organizationApi.getClosePreview).mockResolvedValue({
      termId: 't1',
      incompleteCourses: [],
      unsubmittedCourses: [{ courseId: 'c9', code: 'BLM909', name: 'Gönderilmemiş', departmentName: 'Bilgisayar', reportStatus: 'Draft' }],
    });
    renderDialog();
    expect(await screen.findByText(/Raporu gönderilmemiş dersler: 1/)).toBeInTheDocument();
    expect(screen.getByText(/BLM909 · Gönderilmemiş/)).toBeInTheDocument();
    const close = screen.getByRole('button', { name: 'Dönemi Kapat' });
    expect(close).toBeEnabled();
    await user.click(close);
    expect(organizationApi.changeTermStatus).toHaveBeenCalledWith('t1', 'Closed', false);
  });

  it('K43_PreviewErrorOffersRetryAndBlocksClosing', async () => {
    vi.mocked(organizationApi.getClosePreview).mockRejectedValue(new Error('Sunucuya ulaşılamadı.'));
    renderDialog();
    expect(await screen.findByRole('alert')).toHaveTextContent('Sunucuya ulaşılamadı.');
    expect(screen.getByRole('button', { name: 'Tekrar Dene' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Dönemi Kapat' })).toBeDisabled();
  });
});
