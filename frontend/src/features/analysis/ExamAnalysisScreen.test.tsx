/* Analiz ekranındaki yeni ölçüleri, tek sayı biçimini, rapor indirmeyi ve rapor bilgisi girişini sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactElement } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { AnalysisResponse, DownloadedReport, TermAnalysisResponse } from '../../types/api';
import { downloadBlob } from '../exams/downloadBlob';
import { AnalysisPage } from './AnalysisPage';
import { TermAnalysisPage } from './TermAnalysisPage';

vi.mock('../../services/examApi', () => ({
  getAnalysis: vi.fn(),
  getTermAnalysis: vi.fn(),
  downloadReport: vi.fn(),
  getExamReportInfo: vi.fn(),
  saveExamReportInfo: vi.fn(),
}));
vi.mock('../../services/examCommentaryApi', () => ({
  getExamCommentary: () => Promise.resolve({ examCompleted: true, canEdit: false, aiConfigured: false, aiModel: null, aiMessage: null, saved: null }),
  createCommentaryDraft: vi.fn(),
  saveExamCommentary: vi.fn(),
}));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));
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
  summary: { totalStudents: 4, participatingStudents: 3, average: 56.333333, median: 50, standardDeviation: 12.4721, minimum: 49, maximum: 70, successRate: 66.67, successThreshold: 50, successMessage: null, passedCount: 2, averageExcludingLowScores: 56.33, outcomeSuccessThreshold: 60, absentStudents: 1 },
  general: { courseCode: 'BLM101', courseName: 'Ders', examType: 'Vize', examFormat: 'Karma', questionCount: 2, maximumScore: 100 },
  students: [{ studentId: 's1', studentNumber: '100', studentName: 'Deneme Öğrenci', status: 'Değerlendirildi', score: 70 }],
  selectedStudent: {
    studentId: 's1', studentNumber: '100', studentName: 'Deneme Öğrenci', status: 'Değerlendirildi', bookletCode: 'A', rawScore: 70, adjustedScore: 70, correctCount: 1, wrongCount: 0, blankCount: 0, questions: [],
    learningOutcomes: [{ id: 'o1', code: 'ÖÇ1', description: 'Öğrenci çıktısı', successRate: 87.5, status: 'Başarılı', contributions: [] }],
  },
  scoreDistribution: [],
  questions: [
    { questionNumber: 1, successRate: 66.67, correctCount: 2, participatingCount: 3, wrongCount: 1, blankCount: 0, correctRate: 66.67, wrongRate: 33.33, blankRate: 0, difficulty: 0.67, difficultyLevel: 2, discrimination: null, discriminationNote: 'Yetersiz veri', points: 60, meanPoints: 40 },
  ],
  choices: [
    {
      questionNumber: 1, bookletCode: 'A', blankCount: 0, participatingCount: 3, groupSize: null, groupNote: 'Yetersiz veri',
      choices: [
        { option: 'A', count: 2, percentage: 66.67, isCorrect: true },
        { option: 'B', count: 1, percentage: 33.33, isCorrect: false, upperGroupCount: 4, lowerGroupCount: 1, needsReview: true },
        { option: 'C', count: 0, percentage: 0, isCorrect: false, isNonFunctional: true },
      ],
    },
  ],
  learningOutcomes: [
    { id: 'o1', code: 'ÖÇ1', description: 'Ölçülen çıktı', questionNumbers: [1], successRate: 66.666666, roundedSuccessRate: 66.67, distributedPoints: 60, shares: [{ questionNumber: 1, sharePercent: 100 }], status: 'Başarılı', measuringQuestionCount: 1, studentCount: 3, contributions: [{ questionNumber: 1, points: 60, sharePercent: 100, isExcluded: false, successRate: 66.67, contribution: 66.67 }] },
    { id: 'o2', code: 'ÖÇ2', description: 'Bağlantısız çıktı', questionNumbers: [], successRate: null, roundedSuccessRate: null, distributedPoints: 0, shares: [], status: 'Ölçülmedi', measuringQuestionCount: 0, studentCount: 0, contributions: [] },
  ],
  letterDistribution: [{ letter: 'AA', count: 0, percentage: 0 }, { letter: 'FF', count: 1, percentage: 33.33 }],
  scoreRanges: [{ label: '50–54', count: 1, percentage: 33.33 }],
  openEndedDistributions: [{ questionNumber: 2, maximumPoints: 40, participatingCount: 3, averageScore: 16.333333, bands: [{ label: 'Tam', count: 1, percentage: 33.33 }] }],
};

const term: TermAnalysisResponse = {
  summary: { totalStudents: 3, participatingStudents: 3, weightedAverage: 66.6666, successRate: 66.67, midtermAverage: null, finalAverage: null, makeUpAverage: null, effectiveExamLabel: 'Final', midtermWeight: 40, finalWeight: 60, passedCount: 2, median: 70.5, standardDeviation: 8.25, minimum: 41.125, maximum: 93 },
  students: [],
  letterDistribution: [],
  scoreDistribution: [],
  isFrozen: false,
};

const file: DownloadedReport = { blob: new Blob(['x']), fileName: 'blm101-rapor.pdf' };

function renderAt(path: string, route: string, element: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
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

const renderAnalysis = () => renderAt('/course/c1/analysis/e1', '/course/:courseId/analysis/:examId', <AnalysisPage />);
const renderTerm = () => renderAt('/course/c1/term', '/course/:courseId/term', <TermAnalysisPage />);
const rowOf = (text: string) => within(screen.getByText(text).closest('tr') as HTMLElement);

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getAnalysis).mockResolvedValue(analysis);
  vi.mocked(examApi.getTermAnalysis).mockResolvedValue(term);
  vi.mocked(examApi.getExamReportInfo).mockResolvedValue({ examId: 'e1', examDate: null, evaluationNote: null });
});

describe('Sınav analiz ekranı', () => {
  it('B4_AnalysisPageShowsCommentaryCardAfterOutcomeTable', async () => {
    renderAnalysis();
    const heading = await screen.findByRole('heading', { name: 'Değerlendirme ve İyileştirme Önerileri' });
    const outcomes = screen.getByRole('table', { name: /Öğrenme çıktı/i });
    expect(outcomes.compareDocumentPosition(heading) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
  });

  it('Y5_9_ItemAnalysisTableShowsInsufficientData', async () => {
    renderAnalysis();
    const table = within(await screen.findByRole('table', { name: 'Madde analizi' }));
    expect(table.getByText('0,67')).toBeInTheDocument();
    expect(table.getByText('Yetersiz veri')).toBeInTheDocument();
    expect(table.getByText('2 (%66,67)')).toBeInTheDocument();
    expect(table.getByText('1 (%33,33)')).toBeInTheDocument();
  });

  it('Y5_4_Y5_5_PassRateAndLetterDistributionAreShown', async () => {
    renderAnalysis();
    expect((await screen.findByText('Geçme Oranı')).previousElementSibling).toHaveTextContent('%66,67');
    expect(screen.getByText('Geçen Öğrenci').previousElementSibling).toHaveTextContent('2');
    expect(screen.getByRole('heading', { name: 'Harf Notu Dağılımı' })).toBeInTheDocument();
    expect(screen.getByText('FF').parentElement).toHaveTextContent('%33,33');
    expect(within(screen.getByRole('table', { name: 'Puan aralıkları' })).getByText('50–54')).toBeInTheDocument();
  });

  it('Y5_7_Y5_8_DistractorFlagsAndOpenEndedDistributionAreShown', async () => {
    renderAnalysis();
    expect(await screen.findByText('İncelenmeli')).toBeInTheDocument();
    expect(screen.getByText('İşlevsiz')).toBeInTheDocument();
    expect(screen.getByText('Üst grup: 4 · Alt grup: 1')).toBeInTheDocument();
    expect(screen.getByText('Grup karşılaştırması: Yetersiz veri')).toBeInTheDocument();
    const table = within(screen.getByRole('table', { name: 'Açık uçlu puan dağılımı' }));
    expect(table.getByText('16,33')).toBeInTheDocument();
    expect(table.getByText('1 (%33,33)')).toBeInTheDocument();
  });

  it('Y5_14_Y5_16_OutcomeTableExplainsRateAndMarksUnmeasured', async () => {
    renderAnalysis();
    const table = within(await screen.findByRole('table', { name: 'Öğrenme çıktıları' }));
    expect(table.getByText('Hesap açıklaması')).toBeInTheDocument();
    expect(table.getByRole('columnheader', { name: 'Katkı' })).toBeInTheDocument();
    expect(rowOf('Bağlantısız çıktı').getByText('Ölçülmedi')).toBeInTheDocument();
    expect(screen.queryByText('Tanımlı değil')).not.toBeInTheDocument();
    expect(screen.getByText('Başarı eşiği: %60')).toBeInTheDocument();
  });

  it('Y5_18_SelectedStudentOutcomeSuccessIsShown', async () => {
    renderAnalysis();
    const item = (await screen.findByText('Öğrenci çıktısı')).closest('li') as HTMLElement;
    expect(item).toHaveTextContent('%87,5');
    expect(item).toHaveTextContent('Başarılı');
  });

  it('KK9_ScreenUsesSingleFormatter', async () => {
    const first = renderAnalysis();
    expect((await screen.findByText('Ortalama Puan')).previousElementSibling).toHaveTextContent('56,33');
    expect(screen.getByText('Standart Sapma').previousElementSibling).toHaveTextContent('12,47');
    first.unmount();
    renderTerm();
    expect((await screen.findByText('Ağırlıklı ortalama')).nextElementSibling).toHaveTextContent('66,67');
    expect(screen.getByText('Geçme oranı').nextElementSibling).toHaveTextContent('%66,67');
    expect(screen.getByText('Geçen öğrenci').nextElementSibling).toHaveTextContent('2');
    expect(screen.getByText('Medyan').nextElementSibling).toHaveTextContent('70,5');
    expect(screen.getByText('Standart sapma').nextElementSibling).toHaveTextContent('8,25');
    expect(screen.getByText('En düşük').nextElementSibling).toHaveTextContent('41,13');
    expect(screen.getByText('En yüksek').nextElementSibling).toHaveTextContent('93');
  });

  it('Y5_4_TermScreenShowsPassThresholdFromFacultyRule', async () => {
    vi.mocked(examApi.getTermAnalysis).mockResolvedValue({ ...term, summary: { ...term.summary, passThreshold: 55 } });
    renderTerm();
    expect((await screen.findByText('Geçme sınırı (DC)')).nextElementSibling).toHaveTextContent('55');
  });

  it.each<[string, () => unknown, string, string]>([
    ['analysis', renderAnalysis, 'analysis', 'e1'],
    ['term', renderTerm, 'term', 'c1'],
  ])('Y5_31_ThreeFormatsDownload_%s', async (_name, renderPage, target, id) => {
    vi.mocked(examApi.downloadReport).mockResolvedValue(file);
    const user = userEvent.setup();
    renderPage();
    for (const [label, format] of [['PDF İndir', 'pdf'], ['Excel İndir', 'xlsx'], ['Word İndir', 'docx']]) {
      await user.click(await screen.findByRole('button', { name: label }));
      await waitFor(() => expect(examApi.downloadReport).toHaveBeenLastCalledWith(target, id, format));
    }
    await waitFor(() => expect(downloadBlob).toHaveBeenCalledWith(file.blob, 'blm101-rapor.pdf'));
  });

  it('Y5_31_DownloadDisablesButtonsAndShowsServerError', async () => {
    let fail: (error: Error) => void = () => undefined;
    vi.mocked(examApi.downloadReport).mockReturnValue(new Promise<DownloadedReport>((_resolve, reject) => { fail = reject; }));
    const user = userEvent.setup();
    renderAnalysis();
    await user.click(await screen.findByRole('button', { name: 'PDF İndir' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Word İndir' })).toBeDisabled());
    fail(new Error('Sınav tamamlanmadan analiz raporu görüntülenemez.'));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sınav tamamlanmadan analiz raporu görüntülenemez.');
    expect(screen.getByRole('button', { name: 'Word İndir' })).toBeEnabled();
    expect(downloadBlob).not.toHaveBeenCalled();
  });

  it('Y5_33_ReportInfoIsSavedWithDateAndNote', async () => {
    vi.mocked(examApi.saveExamReportInfo).mockResolvedValue({ examId: 'e1', examDate: '2026-11-20', evaluationNote: 'Sınav verimli geçti.' });
    const user = userEvent.setup();
    renderAnalysis();
    await user.type(await screen.findByLabelText('Sınav tarihi'), '2026-11-20');
    const note = screen.getByLabelText('Sınavın Değerlendirmesi');
    expect(note).toHaveAttribute('maxlength', '2000');
    await user.type(note, '  Sınav verimli geçti. ');
    await user.click(screen.getByRole('button', { name: 'Rapor Bilgilerini Kaydet' }));
    await waitFor(() => expect(examApi.saveExamReportInfo).toHaveBeenCalledWith('e1', { examDate: '2026-11-20', evaluationNote: 'Sınav verimli geçti.' }));
    expect(await screen.findByText('Rapor bilgileri kaydedildi.')).toBeInTheDocument();
  });

  it('KK7_Y6_12_ReportInfoIsDisabledInClosedTerm', async () => {
    vi.mocked(examApi.getExamReportInfo).mockResolvedValue({ examId: 'e1', examDate: '2026-11-20', evaluationNote: 'Kayıtlı metin', isLocked: true });
    renderAnalysis();
    expect(await screen.findByText('Dönem kapalı, değiştirilemez')).toBeInTheDocument();
    expect(screen.getByLabelText('Sınav tarihi')).toBeDisabled();
    expect(screen.getByLabelText('Sınavın Değerlendirmesi')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Rapor Bilgilerini Kaydet' })).toBeDisabled();
  });

  it('Y5_33_ReportInfoShowsPermissionErrorOnSave', async () => {
    vi.mocked(examApi.saveExamReportInfo).mockRejectedValue(new Error('Sınav bulunamadı veya erişim yetkiniz yok.'));
    const user = userEvent.setup();
    renderAnalysis();
    await user.click(await screen.findByRole('button', { name: 'Rapor Bilgilerini Kaydet' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Sınav bulunamadı veya erişim yetkiniz yok.');
    expect(examApi.saveExamReportInfo).toHaveBeenCalledWith('e1', { examDate: null, evaluationNote: null });
  });

  it('Y5_33_ReportInfoLoadErrorOffersRetry', async () => {
    vi.mocked(examApi.getExamReportInfo)
      .mockRejectedValueOnce(new Error('Rapor bilgileri alınamadı.'))
      .mockResolvedValue({ examId: 'e1', examDate: '2026-11-20', evaluationNote: 'Kayıtlı metin' });
    const user = userEvent.setup();
    renderAnalysis();
    await user.click(await screen.findByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByDisplayValue('Kayıtlı metin')).toBeInTheDocument();
    expect(screen.getByLabelText('Sınav tarihi')).toHaveValue('2026-11-20');
  });
});
