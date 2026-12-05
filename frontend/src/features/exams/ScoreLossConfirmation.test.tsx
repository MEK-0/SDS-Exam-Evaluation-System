// Soru puanı silen ve elle verilmiş nihai notu ezen kayıtlarda onay penceresini doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../services/apiError';
import * as examApi from '../../services/examApi';
import type { QuestionScoreSheet } from '../../types/api';
import { QuestionScoreGrid } from './QuestionScoreGrid';

vi.mock('../../services/examApi', () => ({
  getQuestionScores: vi.fn(),
  saveQuestionScores: vi.fn(),
  saveOpenEndedGrade: vi.fn(),
  importOpenEndedGrades: vi.fn(),
  downloadQuestionScoreTemplate: vi.fn(),
}));

function sheet(isFinalized: boolean): QuestionScoreSheet {
  return {
    examId: 'e1',
    maximumScore: 50,
    isFinalized,
    questions: [{ questionNumber: 1, maximumPoints: 20 }, { questionNumber: 2, maximumPoints: 30 }],
    students: [{
      importedStudentId: 's1',
      studentNumber: '2001',
      studentName: 'Ali Veli',
      status: 'Graded',
      scores: [{ questionNumber: 1, points: 15 }, { questionNumber: 2, points: 25 }],
      enteredTotal: 40,
      rawScore: 40,
      adjustedScore: 95,
      isEntryComplete: true,
      hasOpticalRecord: null,
      hasConflict: false,
      opticalScore: null,
    }],
    conflictCount: 0,
  };
}

function renderGrid() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <QuestionScoreGrid examId="e1" title="Not Yükleme" />
    </QueryClientProvider>,
  );
}

async function confirmReason(user: ReturnType<typeof userEvent.setup>) {
  const dialog = within(await screen.findByRole('dialog', { name: 'Not Değişikliği Gerekçesi' }));
  await user.type(dialog.getByLabelText('Gerekçe'), 'Kağıt okundu');
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }));
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('Puan kaybı onayı', () => {
  it('Y2_20_AbsentOverQuestionScoresAsksBeforeDeleting', async () => {
    vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet(false));
    vi.mocked(examApi.saveOpenEndedGrade)
      .mockRejectedValueOnce(new ApiError('Onay gerekli', [], 409, { questionScoreCount: 2 }))
      .mockResolvedValue({} as never);
    const user = userEvent.setup();
    renderGrid();
    await user.click(await screen.findByRole('button', { name: 'Girmedi işaretle' }));
    await confirmReason(user);
    const dialog = within(await screen.findByRole('dialog', { name: 'Soru puanları silinecek' }));
    expect(dialog.getByText('2 soru puanı silinecek. Devam edilsin mi?')).toBeInTheDocument();
    expect(examApi.saveOpenEndedGrade).toHaveBeenCalledTimes(1);
    await user.click(dialog.getByRole('button', { name: 'Puanları Sil ve Kaydet' }));
    await waitFor(() => expect(examApi.saveOpenEndedGrade).toHaveBeenLastCalledWith('e1', 's1', null, true, 'Kağıt okundu', true));
    await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  });

  it('Y2_20_CorrectionOverHandGivenScoreAsksBeforeReplacing', async () => {
    vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet(true));
    vi.mocked(examApi.saveQuestionScores)
      .mockRejectedValueOnce(new ApiError('Onay gerekli', [], 409, { overriddenStudentCount: 1 }))
      .mockResolvedValue(sheet(true));
    const user = userEvent.setup();
    renderGrid();
    const input = await screen.findByLabelText('2001 S1 puanı');
    await user.clear(input);
    await user.type(input, '10');
    await user.click(screen.getByRole('button', { name: 'Puanları Kaydet (1 öğrenci)' }));
    await confirmReason(user);
    const dialog = within(await screen.findByRole('dialog', { name: 'Elle verilmiş nihai not değişecek' }));
    await user.click(dialog.getByRole('button', { name: 'Notu Değiştir ve Kaydet' }));
    await waitFor(() => expect(examApi.saveQuestionScores).toHaveBeenLastCalledWith('e1', {
      students: [{ importedStudentId: 's1', scores: [{ questionNumber: 1, points: 10 }] }],
      reason: 'Kağıt okundu',
      confirmOverrideReplacement: true,
    }));
  });

  it('Y2_20_CancellingConfirmationSendsNothingMore', async () => {
    vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet(false));
    vi.mocked(examApi.saveOpenEndedGrade).mockRejectedValue(new ApiError('Onay gerekli', [], 409, { questionScoreCount: 2 }));
    const user = userEvent.setup();
    renderGrid();
    await user.click(await screen.findByRole('button', { name: 'Girmedi işaretle' }));
    await confirmReason(user);
    const dialog = within(await screen.findByRole('dialog', { name: 'Soru puanları silinecek' }));
    await user.click(dialog.getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(examApi.saveOpenEndedGrade).toHaveBeenCalledTimes(1);
  });
});
