/* GradeEditingPage için ham, 100'lük ve nihai not sütunlarını ile bekleyen iptal önerisi uyarısını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { GradeRow, GradesResponse } from '../../types/api';
import { GradeEditingPage } from './GradeEditingPage';

vi.mock('../../services/examApi', () => ({
  getGrades: vi.fn(),
  calculateGrades: vi.fn(),
  updateGrade: vi.fn(),
  addBonus: vi.fn(),
  importProjectGrades: vi.fn(),
  saveOpenEndedGrade: vi.fn(),
}));

const getGrades = vi.mocked(examApi.getGrades);

function row(overrides: Partial<GradeRow>): GradeRow {
  return {
    resultId: 'r1',
    importedStudentId: 's1',
    studentNumber: '2001',
    studentName: 'Ali Veli',
    rawScore: 120,
    adjustedScore: 100,
    adjustmentAmount: 0,
    projectScore: null,
    status: 'Graded',
    updatedAt: '2026-01-01T00:00:00Z',
    letterGrade: 'AA',
    scaledScore: 100,
    isManuallyAdjusted: false,
    ...overrides,
  };
}

function response(pending: number, rows: GradeRow[]): GradesResponse {
  return {
    rows,
    summary: { totalStudentCount: rows.length, gradedStudentCount: rows.length, absentStudentCount: 0, averageScore: 90, medianScore: 90, standardDeviation: 1, highestScore: 100, lowestScore: 80 },
    calculatedAt: '2026-01-01T00:00:00Z',
    pendingCancellationSuggestionCount: pending,
    maximumScore: 120,
    manuallyAdjustedStudentIds: rows.filter(item => item.isManuallyAdjusted).map(item => item.importedStudentId),
    isFinalized: false,
    finalizedAt: null,
  };
}

function renderPage(search = '') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/final/grades?examId=e1' + search]}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/grades" element={<GradeEditingPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('GradeEditingPage', () => {
  it('Y3_16_K7_GradeTableShowsRawScaledAndFinal', async () => {
    getGrades.mockResolvedValue(response(0, [
      row({}),
      row({ importedStudentId: 's2', resultId: 'r2', studentNumber: '2002', studentName: 'Ayşe Kaya', rawScore: 60, scaledScore: 50, adjustedScore: 55, isManuallyAdjusted: true }),
    ]));
    renderPage();
    await screen.findByText('Ali Veli');
    expect(screen.getByRole('columnheader', { name: /Ham Puan/ })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: /100'lük Karşılık/ })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: /Nihai Not/ })).toBeInTheDocument();
    const first = within(screen.getByText('Ali Veli').closest('tr') as HTMLElement);
    expect(first.getByText('120')).toBeInTheDocument();
    expect(first.getByText('100')).toBeInTheDocument();
    expect(first.queryByText('Elle')).not.toBeInTheDocument();
    const second = within(screen.getByText('Ayşe Kaya').closest('tr') as HTMLElement);
    expect(second.getByText('60')).toBeInTheDocument();
    expect(second.getByText('50')).toBeInTheDocument();
    expect(second.getByText('Elle')).toBeInTheDocument();
  });

  it('K26_PendingSuggestionWarningShown', async () => {
    getGrades.mockResolvedValue(response(3, [row({})]));
    renderPage();
    expect(await screen.findByText('3 bekleyen soru iptal önerisi var; sınav tamamlanmadan önce karara bağlanmalı.')).toBeInTheDocument();
  });

  it('K26_NoWarningWhenNoPendingSuggestion', async () => {
    getGrades.mockResolvedValue(response(0, [row({})]));
    renderPage();
    await screen.findByText('Ali Veli');
    expect(screen.queryByText(/bekleyen soru iptal önerisi/)).not.toBeInTheDocument();
  });
  it('T2_Y2_21_GradeEditRequiresReasonBeforeSending', async () => {
    getGrades.mockResolvedValue(response(0, [row({})]));
    vi.mocked(examApi.updateGrade).mockResolvedValue(response(0, [row({ adjustedScore: 90 })]));
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Ali Veli');
    const input = screen.getByDisplayValue('100');
    await user.clear(input);
    await user.type(input, '90');
    await user.tab();
    expect(await screen.findByText(/Gerekçeye öğrenci adı veya numarası yazmayın/)).toBeInTheDocument();
    await user.type(screen.getByLabelText('Gerekçe'), '   ');
    await user.click(within(screen.getByRole('dialog', { name: 'Not Değişikliği Gerekçesi' })).getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Not değişikliği için gerekçe girilmelidir.')).toBeInTheDocument();
    expect(examApi.updateGrade).not.toHaveBeenCalled();
    await user.clear(screen.getByLabelText('Gerekçe'));
    await user.type(screen.getByLabelText('Gerekçe'), 'Kağıt yeniden okundu');
    await user.click(within(screen.getByRole('dialog', { name: 'Not Değişikliği Gerekçesi' })).getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(examApi.updateGrade).toHaveBeenCalledWith('e1', 's1', 90, 'Kağıt yeniden okundu'));
  });

  it('T2_Y3_22_BonusRequiresReason', async () => {
    getGrades.mockResolvedValue(response(0, [row({})]));
    vi.mocked(examApi.addBonus).mockResolvedValue(response(0, [row({})]));
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Ali Veli');
    await user.click(screen.getAllByRole('checkbox')[1]);
    await user.click(screen.getByRole('button', { name: 'Bonus Ekle' }));
    await user.type(screen.getByPlaceholderText('Bonus puanı'), '5');
    await user.click(screen.getByRole('button', { name: 'Bonusu Uygula' }));
    expect(await screen.findByText('Not değişikliği için gerekçe girilmelidir.')).toBeInTheDocument();
    expect(examApi.addBonus).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText('Gerekçe'), 'Ek çalışma');
    await user.click(screen.getByRole('button', { name: 'Bonusu Uygula' }));
    await waitFor(() => expect(examApi.addBonus).toHaveBeenCalledWith('e1', ['s1'], 5, expect.any(String), 'Ek çalışma'));
  });

  it('T2_Y2_21_OpenEndedGradeEditRequiresReason', async () => {
    getGrades.mockResolvedValue(response(0, [row({})]));
    vi.mocked(examApi.saveOpenEndedGrade).mockResolvedValue(response(0, [row({ rawScore: 80 })]));
    const user = userEvent.setup();
    renderPage('&mode=open-ended');
    await screen.findByText('Ali Veli');
    const input = screen.getByDisplayValue('120');
    await user.clear(input);
    await user.type(input, '80');
    await user.tab();
    const dialog = within(await screen.findByRole('dialog', { name: 'Not Değişikliği Gerekçesi' }));
    await user.click(dialog.getByRole('button', { name: 'Kaydet' }));
    expect(await screen.findByText('Not değişikliği için gerekçe girilmelidir.')).toBeInTheDocument();
    expect(examApi.saveOpenEndedGrade).not.toHaveBeenCalled();
    await user.type(screen.getByLabelText('Gerekçe'), 'Puan düzeltmesi');
    await user.click(dialog.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(examApi.saveOpenEndedGrade).toHaveBeenCalledWith('e1', 's1', 80, false, 'Puan düzeltmesi'));
  });

  it('KK7_Y2_30_FinalizedExamShowsBadgeAndSkipsRecalculation', async () => {
    getGrades.mockResolvedValue({ ...response(0, [row({}), row({ importedStudentId: 's2', resultId: 'r2', studentName: 'Ayşe Kaya', status: 'NotEntered' })]), isFinalized: true, finalizedAt: '2026-02-01T00:00:00Z' });
    renderPage();
    expect(await screen.findByText('Kesinleşti')).toBeInTheDocument();
    expect(screen.getByText(/Notlar yeniden hesaplanamaz/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Yeniden Hesapla/ })).not.toBeInTheDocument();
    expect(examApi.calculateGrades).not.toHaveBeenCalled();
  });

  it('KK7_Y8_7_FinalizedCorrectionDialogWarns', async () => {
    getGrades.mockResolvedValue({ ...response(0, [row({})]), isFinalized: true, finalizedAt: '2026-02-01T00:00:00Z' });
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Ali Veli');
    const input = screen.getByDisplayValue('100');
    await user.clear(input);
    await user.type(input, '90');
    await user.tab();
    const dialog = within(await screen.findByRole('dialog', { name: 'Not Değişikliği Gerekçesi' }));
    expect(dialog.getByText(/Düzeltme sabitlenmiş sonucu değiştirir/)).toBeInTheDocument();
  });

  it.each([true, false])('KK7_Y2_30_CorrectedOpenEndedRowIsNotSentAgain_finalized_%s', async isFinalized => {
    getGrades.mockResolvedValue({ ...response(0, [row({ rawScore: 85, adjustedScore: 95, scaledScore: null })]), isFinalized, finalizedAt: isFinalized ? '2026-02-01T00:00:00Z' : null });
    const user = userEvent.setup();
    renderPage('&mode=open-ended');
    await screen.findByText('Ali Veli');
    expect(screen.getByText('95')).toBeInTheDocument();
    await user.click(screen.getByDisplayValue('85'));
    await user.tab();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(screen.queryByRole('dialog', { name: 'Not Değişikliği Gerekçesi' })).not.toBeInTheDocument();
    expect(examApi.saveOpenEndedGrade).not.toHaveBeenCalled();
  });

  it('Y2_21_SaveSkipsRowsWithoutAScore', async () => {
    getGrades.mockResolvedValue(response(0, [row({ status: 'Absent', rawScore: null, adjustedScore: null, scaledScore: null })]));
    const user = userEvent.setup();
    renderPage('&mode=open-ended');
    await screen.findByText('Ali Veli');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(screen.queryByRole('dialog', { name: 'Not Değişikliği Gerekçesi' })).not.toBeInTheDocument();
  });

  it('KK7_Y2_30_DraftExamShowsNoFinalizedNotice', async () => {
    getGrades.mockResolvedValue(response(0, [row({})]));
    renderPage();
    await screen.findByText('Ali Veli');
    expect(screen.queryByText('Kesinleşti')).not.toBeInTheDocument();
  });

  it('H20_DraftExamWithGradedRowsRecalculatesOnEntry', async () => {
    getGrades.mockResolvedValue(response(0, [row({})]));
    vi.mocked(examApi.calculateGrades).mockResolvedValue(response(0, [row({})]));
    renderPage();
    await waitFor(() => expect(examApi.calculateGrades).toHaveBeenCalledTimes(1));
  });

  it('KK7_Y2_30_CompletedOpenEndedCorrectionCanBeRevertedToStoredRawScore', async () => {
    getGrades.mockResolvedValue({ ...response(0, [row({ rawScore: 85, adjustedScore: 95, scaledScore: null })]), isFinalized: true, finalizedAt: '2026-02-01T00:00:00Z' });
    vi.mocked(examApi.saveOpenEndedGrade).mockResolvedValue(response(0, [row({ rawScore: 85 })]));
    const user = userEvent.setup();
    renderPage('&mode=open-ended');
    await screen.findByText('Ali Veli');
    const input = screen.getByDisplayValue('85');
    await user.clear(input);
    await user.type(input, '85');
    await user.tab();
    expect(await screen.findByRole('dialog', { name: 'Not Değişikliği Gerekçesi' })).toBeInTheDocument();
  });
});
