// Dönem karşılaştırma ekranının değerlerini, sürüm uyarılarını, durumlarını ve indirmelerini sınar.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as catalogApi from '../../services/catalogApi';
import * as courseApi from '../../services/courseApi';
import * as examApi from '../../services/examApi';
import type { Course, TermComparisonResponse, TermComparisonRow } from '../../types/api';
import { TermComparisonPage } from './TermComparisonPage';

vi.mock('../../services/catalogApi', () => ({ getTermComparison: vi.fn() }));
vi.mock('../../services/courseApi', () => ({ getCourse: vi.fn() }));
vi.mock('../../services/examApi', () => ({ downloadReport: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));
vi.mock('recharts', () => ({
  ResponsiveContainer: () => null,
  Bar: () => null,
  BarChart: () => null,
  CartesianGrid: () => null,
  Legend: () => null,
  Tooltip: () => null,
  XAxis: () => null,
  YAxis: () => null,
}));

const base: TermComparisonRow = {
  courseId: 'c0', termId: 't0', academicYear: '2024-2025', season: 'Fall', termName: '2024-2025 Güz', status: 'Closed',
  hasData: false, participatingStudents: null, average: null, passRate: null, isFrozen: false, methodVersion: null,
  note: null, outcomeVersionNos: [], outcomeVersionChanged: false, outcomes: [],
};

const comparison: TermComparisonResponse = {
  catalogCourseId: 'cc1',
  courseCode: 'BLM101',
  courseName: 'Programlama',
  departmentName: 'Bilgisayar',
  terms: [
    base,
    {
      ...base, courseId: 'c1', termId: 't1', termName: '2025-2026 Güz', hasData: true, participatingStudents: 18, average: 64.25,
      passRate: 66.66666, isFrozen: true, methodVersion: 1, outcomeVersionNos: [1],
      outcomes: [{ outcomeId: 'o1', successRate: 55.5, earnedPoints: 5.55, distributedPoints: 10 }],
    },
    {
      ...base, courseId: 'c2', termId: 't2', termName: '2026-2027 Güz', status: 'Open', hasData: true, participatingStudents: 20,
      average: 70, passRate: 80, outcomeVersionNos: [2], outcomeVersionChanged: true,
      outcomes: [{ outcomeId: 'o2', successRate: null, earnedPoints: 0, distributedPoints: 0 }],
    },
  ],
  outcomes: [
    { outcomeId: 'o1', code: 'ÖÇ1', versionNo: 1, description: 'Eski tanım', displayOrder: 1 },
    { outcomeId: 'o2', code: 'ÖÇ1', versionNo: 2, description: 'Yeni tanım', displayOrder: 1 },
  ],
  hasMultipleOutcomeVersions: true,
  definitionChanges: [{ code: 'ÖÇ1', versions: [{ versionNo: 1, description: 'Eski tanım' }, { versionNo: 2, description: null }] }],
  canCompare: true,
  message: null,
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c2/term-comparison']}>
        <Routes>
          <Route path="/course/:courseId/term-comparison" element={<TermComparisonPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(courseApi.getCourse).mockResolvedValue({ id: 'c2', catalogCourseId: 'cc1' } as Course);
});

describe('TermComparisonPage', () => {
  it('Y5_22_TableShowsTermValuesAndNoData', async () => {
    vi.mocked(catalogApi.getTermComparison).mockResolvedValue(comparison);
    renderPage();
    const table = await screen.findByRole('table', { name: 'Dönem özeti' });
    const rows = within(table).getAllByRole('row');
    expect(within(rows[1]).getAllByRole('cell', { name: 'Veri yok' })).toHaveLength(3);
    expect(within(rows[2]).getByRole('cell', { name: '64,25' })).toBeInTheDocument();
    expect(within(rows[2]).getByRole('cell', { name: '%66,67' })).toBeInTheDocument();
    expect(within(rows[2]).getByText('Sabitlenmiş')).toBeInTheDocument();
    expect(within(rows[3]).getByText('Sürüm değişti')).toBeInTheDocument();
    expect(catalogApi.getTermComparison).toHaveBeenCalledWith('cc1');
  });

  it('Y5_23_OutcomeVersionsStaySeparateAndChangesAreListed', async () => {
    vi.mocked(catalogApi.getTermComparison).mockResolvedValue(comparison);
    renderPage();
    const table = await screen.findByRole('table', { name: 'Öğrenme çıktısı karşılaştırması' });
    const rows = within(table).getAllByRole('row');
    expect(rows).toHaveLength(3);
    expect(within(rows[1]).getByRole('cell', { name: '%55,5' })).toBeInTheDocument();
    expect(within(rows[2]).getByRole('cell', { name: 'Ölçülmedi' })).toBeInTheDocument();
    expect(screen.getByRole('note')).toHaveTextContent('farklı öğrenme çıktısı sürümleri');
    expect(screen.getByText('Bu sürümde yok')).toBeInTheDocument();
  });

  it('Y5_22_SingleTermShowsEmptyStateWithoutDownloads', async () => {
    vi.mocked(catalogApi.getTermComparison).mockResolvedValue({ ...comparison, terms: [base], canCompare: false, message: 'En az iki dönem gerekir.' });
    renderPage();
    expect(await screen.findByText('En az iki dönem gerekir.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /İndir/ })).not.toBeInTheDocument();
  });

  it('Y5_22_ErrorShowsServerMessageAndRetries', async () => {
    const user = userEvent.setup();
    vi.mocked(catalogApi.getTermComparison).mockRejectedValueOnce(new Error('Erişim yok.')).mockResolvedValue(comparison);
    renderPage();
    expect(await screen.findByRole('alert')).toHaveTextContent('Erişim yok.');
    await user.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByRole('table', { name: 'Dönem özeti' })).toBeInTheDocument();
  });

  it('KK9_ComparisonDownloadsAllFormats', async () => {
    const user = userEvent.setup();
    vi.mocked(catalogApi.getTermComparison).mockResolvedValue(comparison);
    vi.mocked(examApi.downloadReport).mockResolvedValue({ blob: new Blob(), fileName: 'rapor' });
    renderPage();
    for (const [label, format] of [['Excel İndir', 'xlsx'], ['PDF İndir', 'pdf'], ['Word İndir', 'docx']]) {
      await user.click(await screen.findByRole('button', { name: label }));
      expect(examApi.downloadReport).toHaveBeenLastCalledWith('comparison', 'cc1', format);
    }
  });
});
