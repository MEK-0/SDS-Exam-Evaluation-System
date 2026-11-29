/* WizardStepGuard için tamamlanmamış adıma yönlendirme davranışını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { AnswerKey, ImportPreview, MatchingResponse } from '../../types/api';
import { WizardStepGuard } from './WizardStepGuard';

vi.mock('../../services/examApi', () => ({
  getImportPreview: vi.fn(),
  getAnswerKey: vi.fn(),
  getMatching: vi.fn(),
  getGrades: vi.fn(),
}));

const getImportPreview = vi.mocked(examApi.getImportPreview);
const getAnswerKey = vi.mocked(examApi.getAnswerKey);
const getMatching = vi.mocked(examApi.getMatching);

const preview = { opticalFileName: 'optik.txt', classListFileNames: ['liste.xlsx'] } as ImportPreview;
const completeKey = { isComplete: true } as AnswerKey;
const unconfirmedMatching = { summary: { isConfirmed: false } } as MatchingResponse;

function renderAt(path: string, step: 2 | 3 | 4 | 5) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/new" element={<p>Dosya adımı</p>} />
          <Route path="/course/:courseId/exam/:examType/answer-key" element={<p>Cevap anahtarı adımı</p>} />
          <Route path="/course/:courseId/exam/:examType/matching" element={<p>Eşleştirme adımı</p>} />
          <Route path="/course/:courseId/exam/:examType/grades" element={<WizardStepGuard step={step}><p>Not adımı</p></WizardStepGuard>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  getImportPreview.mockResolvedValue(preview);
  getAnswerKey.mockResolvedValue(completeKey);
  getMatching.mockResolvedValue(unconfirmedMatching);
});

describe('WizardStepGuard', () => {
  it('R9_2_IncompleteStepRedirectsToFirstIncompleteStep', async () => {
    renderAt('/course/c1/exam/final/grades?examId=e1', 4);
    expect(await screen.findByText('Eşleştirme adımı')).toBeInTheDocument();
    expect(screen.queryByText('Not adımı')).toBeNull();
  });

  it('R9_2_RedirectsToFileStepWhenNoFilesUploaded', async () => {
    getImportPreview.mockResolvedValue({ opticalFileName: '', classListFileNames: [] } as unknown as ImportPreview);
    renderAt('/course/c1/exam/final/grades?examId=e1', 4);
    expect(await screen.findByText('Dosya adımı')).toBeInTheDocument();
  });

  it('R9_2_CompletedPreviousStepsRenderPage', async () => {
    getMatching.mockResolvedValue({ summary: { isConfirmed: true } } as MatchingResponse);
    renderAt('/course/c1/exam/final/grades?examId=e1', 4);
    expect(await screen.findByText('Not adımı')).toBeInTheDocument();
  });
});
