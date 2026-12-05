/* Not Düzenleme adımında not listesinin CSV yerine üç biçimde indirildiğini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import { downloadBlob } from './downloadBlob';
import { GradeEditingPage } from './GradeEditingPage';

vi.mock('../../services/examApi', () => ({ getGrades: vi.fn(), calculateGrades: vi.fn(), downloadReport: vi.fn() }));
vi.mock('./downloadBlob', () => ({ downloadBlob: vi.fn() }));

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getGrades).mockResolvedValue({
    rows: [],
    summary: { totalStudentCount: 0, gradedStudentCount: 0, absentStudentCount: 0, averageScore: 56.333333, medianScore: null, standardDeviation: null, highestScore: null, lowestScore: null },
    calculatedAt: null,
    pendingCancellationSuggestionCount: 0,
    maximumScore: 100,
    manuallyAdjustedStudentIds: [],
    isFinalized: true,
    finalizedAt: null,
  });
});

describe('Not listesi indirme', () => {
  it('R14_8_GradeListDownloadsXlsx', async () => {
    const file = { blob: new Blob(['x']), fileName: 'not-listesi.xlsx' };
    vi.mocked(examApi.downloadReport).mockResolvedValue(file);
    const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
    const user = userEvent.setup();
    render(
      <QueryClientProvider client={client}>
        <MemoryRouter initialEntries={['/course/c1/exam/final/grades?examId=e1']}>
          <Routes>
            <Route path="/course/:courseId/exam/:examType/grades" element={<GradeEditingPage />} />
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    );
    await user.click(await screen.findByRole('button', { name: 'Excel İndir' }));
    await waitFor(() => expect(examApi.downloadReport).toHaveBeenCalledWith('grades', 'e1', 'xlsx'));
    await waitFor(() => expect(downloadBlob).toHaveBeenCalledWith(file.blob, 'not-listesi.xlsx'));
    expect(screen.getByRole('button', { name: 'PDF İndir' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Word İndir' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Excel'e Aktar/ })).not.toBeInTheDocument();
    expect(screen.getByText('56,33')).toBeInTheDocument();
  });
});
