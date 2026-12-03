/* Analizde dağıtılan puanın ve dönem raporunda çıktı tanımı değişti notunun gösterildiğini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import type { ReactElement } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { AnalysisResponse, TermAnalysisResponse } from '../../types/api';
import { AnalysisPage } from './AnalysisPage';
import { TermAnalysisPage } from './TermAnalysisPage';

vi.mock('../../services/examApi', () => ({ getAnalysis: vi.fn(), downloadAnalysisExcel: vi.fn(), getTermAnalysis: vi.fn(), downloadTermAnalysisExcel: vi.fn() }));
vi.mock('./FrozenTermNotice', () => ({ FrozenTermNotice: () => null }));
vi.mock('recharts', () => ({
  ResponsiveContainer: () => null,
  Bar: () => null,
  BarChart: () => null,
  CartesianGrid: () => null,
  Tooltip: () => null,
  XAxis: () => null,
  YAxis: () => null,
}));

const analysis: AnalysisResponse = {
  summary: { totalStudents: 1, participatingStudents: 1, average: 80, median: 80, standardDeviation: 0, minimum: 80, maximum: 80, successRate: null, successThreshold: null, successMessage: null },
  general: { courseCode: 'BLM101', courseName: 'Ders', examType: 'Vize', examFormat: 'Çoktan Seçmeli', questionCount: 2, maximumScore: 100 },
  students: [],
  selectedStudent: null,
  scoreDistribution: [],
  questions: [],
  choices: [],
  learningOutcomes: [
    { id: 'o1', description: 'Çıktı 1', questionNumbers: [1, 2], successRate: 66.67, distributedPoints: 60, shares: [{ questionNumber: 1, sharePercent: 50 }, { questionNumber: 2, sharePercent: 100 }] },
  ],
};

const termReport: TermAnalysisResponse = {
  summary: { totalStudents: 0, participatingStudents: 0, weightedAverage: null, successRate: null, midtermAverage: null, finalAverage: null, makeUpAverage: null, effectiveExamLabel: 'Final', midtermWeight: 40, finalWeight: 60 },
  students: [],
  letterDistribution: [],
  scoreDistribution: [],
  isFrozen: false,
};

function renderAt(path: string, route: string, element: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path={route} element={element} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('Öğrenme çıktısı raporları', () => {
  it('Y4_1_AnalysisShowsSharesAndDistributedPoints', async () => {
    vi.mocked(examApi.getAnalysis).mockResolvedValue(analysis);
    renderAt('/course/c1/analysis/e1', '/course/:courseId/analysis/:examId', <AnalysisPage />);
    expect(await screen.findByRole('columnheader', { name: 'Dağıtılan Puan' })).toBeInTheDocument();
    expect(screen.getByText('S1 · %50')).toBeInTheDocument();
    expect(screen.getByText('S2')).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: '60' })).toBeInTheDocument();
  });

  it('KK3_Y5_23_TermReportShowsOutcomeChangeNotice', async () => {
    const message = 'Çıktı tanımı değişti: Bu rapordaki sınavlar farklı öğrenme çıktısı sürümlerini kullanıyor (Vize: sürüm 1, Final: sürüm 2).';
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue({ ...termReport, outcomeNotice: { message, exams: [] } });
    renderAt('/course/c1/term', '/course/:courseId/term', <TermAnalysisPage />);
    expect(await screen.findByRole('note')).toHaveTextContent(message);
  });
});
