/* Açık uçlu not yükleme adımında kutunun ve değişiklik karşılaştırmasının düzeltilmiş notla yapıldığını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { GradesResponse } from '../../types/api';
import { OpenEndedExamPage } from './OpenEndedExamPage';

vi.mock('../../services/examApi', () => ({
  getGrades: vi.fn(),
  saveOpenEndedGrade: vi.fn(),
  importOpenEndedGrades: vi.fn(),
}));

const grades: GradesResponse = {
  rows: [{ resultId: 'r1', importedStudentId: 's1', studentNumber: '2001', studentName: 'Ali Veli', rawScore: 85, adjustedScore: 95, adjustmentAmount: 10, projectScore: null, status: 'Graded', updatedAt: '2026-01-01T00:00:00Z', letterGrade: 'AA', scaledScore: null, isManuallyAdjusted: true }],
  summary: { totalStudentCount: 1, gradedStudentCount: 1, absentStudentCount: 0, averageScore: 95, medianScore: 95, standardDeviation: 0, highestScore: 95, lowestScore: 95 },
  calculatedAt: '2026-01-01T00:00:00Z',
  pendingCancellationSuggestionCount: 0,
  maximumScore: 100,
  manuallyAdjustedStudentIds: ['s1'],
  isFinalized: true,
  finalizedAt: '2026-02-01T00:00:00Z',
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/final/new?examId=e1&mode=open-ended&step=3']}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/new" element={<OpenEndedExamPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getGrades).mockResolvedValue(grades);
});

describe('OpenEndedExamPage', () => {
  it('KK7_Y2_30_UnchangedCorrectedGradeIsShownAndNotResent', async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Ali Veli');
    expect(screen.getByRole('textbox')).toHaveValue('85');
    expect(screen.getByRole('cell', { name: '95' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(screen.queryByRole('dialog', { name: 'Not Değişikliği Gerekçesi' })).not.toBeInTheDocument();
    expect(examApi.saveOpenEndedGrade).not.toHaveBeenCalled();
  });

  it('KK7_Y2_30_ChangedGradeAsksForReason', async () => {
    vi.mocked(examApi.saveOpenEndedGrade).mockResolvedValue(grades);
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Ali Veli');
    await user.clear(screen.getByRole('textbox'));
    await user.type(screen.getByRole('textbox'), '90');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await user.type(await screen.findByLabelText('Gerekçe'), 'Yeniden okuma');
    await user.click(screen.getAllByRole('button', { name: 'Kaydet' })[1]);
    await waitFor(() => expect(examApi.saveOpenEndedGrade).toHaveBeenCalledWith('e1', 's1', 90, false, 'Yeniden okuma'));
  });

  it('KK7_Y2_30_CompletedCorrectionCanBeRevertedToStoredRawScore', async () => {
    vi.mocked(examApi.getGrades).mockResolvedValue({ ...grades, isFinalized: true, finalizedAt: '2026-02-01T00:00:00Z' });
    vi.mocked(examApi.saveOpenEndedGrade).mockResolvedValue(grades);
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Ali Veli');
    await user.clear(screen.getByRole('textbox'));
    await user.type(screen.getByRole('textbox'), '85');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await user.type(await screen.findByLabelText('Gerekçe'), 'İlk nota dönüş');
    await user.click(screen.getAllByRole('button', { name: 'Kaydet' })[1]);
    await waitFor(() => expect(examApi.saveOpenEndedGrade).toHaveBeenCalledWith('e1', 's1', 85, false, 'İlk nota dönüş'));
  });
});
