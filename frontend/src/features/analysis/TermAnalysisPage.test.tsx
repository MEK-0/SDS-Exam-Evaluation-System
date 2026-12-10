/* Dönem raporunda yalnız plandaki bileşen sütunlarının ve yeni özet sayılarının gösterildiğini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { TermAnalysisResponse } from '../../types/api';
import { TermAnalysisPage } from './TermAnalysisPage';

vi.mock('../../services/examApi', () => ({ getTermAnalysis: vi.fn(), downloadTermAnalysisExcel: vi.fn() }));
vi.mock('./FrozenTermNotice', () => ({ FrozenTermNotice: () => null }));
vi.mock('./TermCommentaryCard', () => ({ TermCommentaryCard: () => null }));
vi.mock('recharts', () => ({
  ResponsiveContainer: () => null,
  Bar: () => null,
  BarChart: () => null,
  CartesianGrid: () => null,
  Tooltip: () => null,
  XAxis: () => null,
  YAxis: () => null,
}));

const report: TermAnalysisResponse = {
  summary: { totalStudents: 19, participatingStudents: 17, weightedAverage: 71, successRate: 100, midtermAverage: 60, finalAverage: null, makeUpAverage: null, effectiveExamLabel: 'Final', midtermWeight: 40, finalWeight: 0, neverAttendedStudents: 2 },
  students: [{ studentNumber: '100', studentName: 'Deneme Öğrenci', midtermScore: 60, finalScore: null, makeUpScore: null, effectiveExamScore: null, weightedScore: 71, letterGrade: 'CB', status: 'Değerlendirildi', quizScore: 78 }],
  letterDistribution: [],
  scoreDistribution: [],
  isFrozen: false,
  components: [
    { component: 'Midterm', weight: 40, average: 60 },
    { component: 'Quiz', weight: 60, average: 78 },
  ],
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/term-analysis']}>
        <Routes>
          <Route path="/course/:courseId/term-analysis" element={<TermAnalysisPage />} />
          <Route path="/course/:courseId/term-comparison" element={<p>Karşılaştırma ekranı</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function metricValue(label: string) {
  return screen.getByText(label).nextElementSibling;
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('TermAnalysisPage', () => {
  it('Y5_21_ReportShowsOnlyPlanComponentColumns', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue(report);
    renderPage();
    expect(await screen.findByRole('columnheader', { name: 'Vize (%40)' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Kısa Sınav (%60)' })).toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: /Final/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('columnheader', { name: 'Büt.' })).not.toBeInTheDocument();
    expect(screen.getByRole('cell', { name: '78' })).toBeInTheDocument();
  });

  it('R7_EffectiveExamColumnIsTitledGecerliSinavWithTooltip', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue({
      ...report,
      components: [{ component: 'Midterm', weight: 40, average: 60 }, { component: 'Final', weight: 60, average: 70 }],
    });
    renderPage();
    const header = await screen.findByRole('columnheader', { name: 'Geçerli Sınav' });
    expect(header).toHaveAttribute('title', 'Dönem notunda kullanılan sınav notu: bütünlemeye girdiyse bütünleme, girmediyse final.');
    expect(screen.queryByText('Eff. Sınav')).not.toBeInTheDocument();
  });

  it('IP8_GroupColumnsAppearOnlyWhenReportHasGroups', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue({
      ...report,
      groups: { midtermGroupWeight: 40, finalGroupWeight: 60 },
      students: [{ ...report.students[0], midtermGroupScore: 65.5, finalGroupScore: 80 }],
    });
    renderPage();
    expect(await screen.findByRole('columnheader', { name: 'Vize Grubu (%40)' })).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Final Grubu (%60)' })).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: '65,5' })).toBeInTheDocument();
  });

  it('IP8_LegacyReportHasNoGroupColumns', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue(report);
    renderPage();
    await screen.findByRole('columnheader', { name: 'Vize (%40)' });
    expect(screen.queryByRole('columnheader', { name: /Grubu/ })).not.toBeInTheDocument();
  });

  it('Y3_20_ReportShowsEvaluatedAndNeverAttendedCounts', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue(report);
    renderPage();
    await screen.findByText('Değerlendirilen');
    expect(metricValue('Değerlendirilen')).toHaveTextContent('17');
    expect(metricValue('Hiçbir sınava girmeyen')).toHaveTextContent('2');
  });

  it('Y3_20_UnknownNeverAttendedCountShowsDash', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue({ ...report, summary: { ...report.summary, neverAttendedStudents: null } });
    renderPage();
    await screen.findByText('Hiçbir sınava girmeyen');
    expect(metricValue('Hiçbir sınava girmeyen')).toHaveTextContent('-');
  });

  it('Y5_22_ReportOpensTermComparison', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue(report);
    renderPage();
    await userEvent.setup().click(await screen.findByRole('button', { name: 'Dönemleri Karşılaştır' }));
    expect(screen.getByText('Karşılaştırma ekranı')).toBeInTheDocument();
  });

  it('K43_FrozenCourseWithoutStudentsShowsEmptyList', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue({ ...report, students: [], isFrozen: true, methodVersion: 1 });
    renderPage();
    expect(await screen.findByText('Raporda öğrenci bulunmuyor.')).toBeInTheDocument();
  });
});
