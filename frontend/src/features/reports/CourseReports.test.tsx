// Öğrenci, öğrenme çıktısı ve örnek kâğıt ekranlarının değerlerini, durumlarını ve indirme seçeneklerini sınar.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactElement } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import * as reportApi from '../../services/reportApi';
import type { CourseOutcomeReport, Exam, SamplePapers, StudentReport } from '../../types/api';
import { CourseOutcomeReportPage } from './CourseOutcomeReportPage';
import { SamplePapersPage } from './SamplePapersPage';
import { StudentReportPage } from './StudentReportPage';

vi.mock('../../services/reportApi', () => ({
  getReportStudents: vi.fn(),
  getStudentReport: vi.fn(),
  getOutcomeReport: vi.fn(),
  getSamplePapers: vi.fn(),
}));
vi.mock('../../services/examApi', () => ({ downloadReport: vi.fn(), getExam: vi.fn() }));
vi.mock('../exams/downloadBlob', () => ({ downloadBlob: vi.fn() }));
vi.mock('../analysis/FrozenTermNotice', () => ({ FrozenTermNotice: () => null }));

const student: StudentReport = {
  courseId: 'c1',
  courseCode: 'BLM101',
  courseName: 'Programlama',
  termName: '2026-2027 Güz',
  studentNumber: '2001',
  studentName: 'Ayşe Işık',
  exams: [{ examId: 'e1', examType: 'Midterm', examTypeName: 'Vize', examDate: '2026-11-05', status: 'Değerlendirildi', score: 72.5 }],
  term: null,
  components: [{ component: 'Midterm', componentName: 'Vize', weight: 40, score: 72.5 }],
  termMessage: 'Final tamamlanmadı.',
  isFrozen: false,
  freezeNotice: null,
  outcomeSuccessThreshold: 50,
  outcomes: [{ outcomeId: 'o1', code: 'ÖÇ1', versionNo: 1, description: 'Döngü kurar', successRate: null, earnedPoints: 0, distributedPoints: 0, status: 'Ölçülmedi' }],
};

const outcomes: CourseOutcomeReport = {
  courseId: 'c1',
  courseCode: 'BLM101',
  courseName: 'Programlama',
  termName: '2026-2027 Güz',
  outcomeSuccessThreshold: 50,
  notice: null,
  outcomes: [
    {
      outcomeId: 'o1', code: 'ÖÇ1', versionNo: 1, description: 'Döngü kurar', successRate: 62.5, earnedPoints: 12.5, distributedPoints: 20, status: 'Başarılı',
      questions: [{ examId: 'e1', examType: 'Midterm', examTypeName: 'Vize', questionNumber: 3, points: 10, sharePercent: 100, isExcluded: false, successRate: 62.5 }],
    },
    { outcomeId: 'o2', code: 'ÖÇ2', versionNo: 1, description: 'Dizi kullanır', successRate: null, earnedPoints: 0, distributedPoints: 0, status: 'Ölçülmedi', questions: [] },
  ],
};

const samples: SamplePapers = {
  examId: 'e1',
  courseId: 'c1',
  courseCode: 'BLM101',
  courseName: 'Programlama',
  examType: 'Midterm',
  examTypeName: 'Vize',
  examDate: null,
  message: null,
  perGroup: 3,
  warning: null,
  papers: [{
    level: 'En yüksek', studentNumber: '2001', studentName: 'Ayşe Işık', bookletCode: 'A', score: 90,
    answers: [{ questionNumber: 1, studentAnswer: 'B', correctAnswer: 'B', points: 10, maximumPoints: 10, note: null }],
  }],
};

function renderAt(path: string, route: string, element: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path={route} element={element} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const renderStudent = () => renderAt('/course/c1/reports/student', '/course/:courseId/reports/student', <StudentReportPage />);
const renderOutcomes = () => renderAt('/course/c1/reports/outcomes', '/course/:courseId/reports/outcomes', <CourseOutcomeReportPage />);
const renderSamples = () => renderAt(
  '/course/c1/exam/Midterm/sample-papers/e1',
  '/course/:courseId/exam/:examType/sample-papers/:examId',
  <SamplePapersPage />,
);

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.downloadReport).mockResolvedValue({ blob: new Blob(), fileName: 'rapor' });
});

describe('StudentReportPage', () => {
  it('Y5_25_StudentPickerShowsReportAndDownloadsWithIdentityByDefault', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getReportStudents).mockResolvedValue([{ studentNumber: '2001', studentName: 'Ayşe Işık' }]);
    vi.mocked(reportApi.getStudentReport).mockResolvedValue(student);
    renderStudent();
    await user.selectOptions(await screen.findByLabelText('Öğrenci'), '2001');
    const exams = await screen.findByRole('table', { name: 'Sınav puanları' });
    expect(within(exams).getByRole('cell', { name: '72,5' })).toBeInTheDocument();
    expect(within(exams).getByRole('cell', { name: '05.11.2026' })).toBeInTheDocument();
    expect(screen.getByRole('note')).toHaveTextContent('Final tamamlanmadı.');
    expect(screen.getByRole('checkbox', { name: 'Kimlik bilgilerini gizle' })).not.toBeChecked();
    expect(screen.getByText(/Yalnız indirilen dosyada uygulanır/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'PDF İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('student', 'c1', 'pdf', { studentNumber: '2001', anonymous: false });
    expect(reportApi.getStudentReport).toHaveBeenCalledWith('c1', '2001');
  });

  it('Y5_25_NoStudentShowsEmptyState', async () => {
    vi.mocked(reportApi.getReportStudents).mockResolvedValue([]);
    renderStudent();
    expect(await screen.findByText('Öğrenci bulunmuyor')).toBeInTheDocument();
  });
});

describe('CourseOutcomeReportPage', () => {
  it('Y5_26_ShowsStatusQuestionsAndDownloads', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getOutcomeReport).mockResolvedValue(outcomes);
    renderOutcomes();
    const table = await screen.findByRole('table', { name: 'ÖÇ1 sürüm 1 ölçen sorular' });
    expect(within(table).getByRole('cell', { name: 'Vize' })).toBeInTheDocument();
    expect(screen.getByText('Ölçülmedi')).toBeInTheDocument();
    expect(screen.getByText('Bu çıktıyı ölçen soru yok.')).toBeInTheDocument();
    expect(screen.queryByRole('checkbox')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Excel İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('outcomes', 'c1', 'xlsx');
  });

  it('Y5_26_ErrorShowsServerMessageAndRetries', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getOutcomeReport).mockRejectedValueOnce(new Error('Ders bulunamadı.')).mockResolvedValue(outcomes);
    renderOutcomes();
    expect(await screen.findByRole('alert')).toHaveTextContent('Ders bulunamadı.');
    await user.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByRole('table', { name: 'ÖÇ1 sürüm 1 ölçen sorular' })).toBeInTheDocument();
  });
});

describe('SamplePapersPage', () => {
  it('Y5_19_Y5_20_ShowsIdentityOnScreenAndHidesInFileByDefault', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue(samples);
    renderSamples();
    expect(await screen.findByText(/2001 — Ayşe Işık/)).toBeInTheDocument();
    const checkbox = screen.getByRole('checkbox', { name: 'Kimlik bilgilerini gizle' });
    expect(checkbox).toBeChecked();
    await user.click(screen.getByRole('button', { name: 'Word İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('samplePapers', 'e1', 'docx', { perGroup: 3, anonymous: true });
    await user.click(checkbox);
    await user.click(screen.getByRole('button', { name: 'Word İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('samplePapers', 'e1', 'docx', { perGroup: 3, anonymous: false });
  });

  it('IP7_OpticalPdfButtonRequestsOpticalExportWithAnonymousFlag', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue(samples);
    vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', evaluationType: 'Mixed' } as Exam);
    renderSamples();
    await user.click(await screen.findByRole('button', { name: 'Optik Görünümlü PDF' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('samplePapersOptical', 'e1', 'pdf', { perGroup: 3, anonymous: true });
    await user.click(screen.getByRole('checkbox', { name: 'Kimlik bilgilerini gizle' }));
    await user.click(screen.getByRole('button', { name: 'Optik Görünümlü PDF' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('samplePapersOptical', 'e1', 'pdf', { perGroup: 3, anonymous: false });
  });

  it('IP7_OpticalPdfButtonIsHiddenForOpenEndedExam', async () => {
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue(samples);
    vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', evaluationType: 'OpenEnded' } as Exam);
    renderSamples();
    await screen.findByText(/2001 — Ayşe Işık/);
    await screen.findByRole('button', { name: 'Word İndir' });
    expect(screen.queryByRole('button', { name: 'Optik Görünümlü PDF' })).not.toBeInTheDocument();
  });

  it('R6_PerGroupSelectorDefaultsToThreeAndRefetchesAndDownloadsWithSameCount', async () => {
    const user = userEvent.setup();
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue(samples);
    vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', evaluationType: 'Mixed' } as Exam);
    renderSamples();
    const select = await screen.findByRole('combobox', { name: 'Her gruptan öğrenci sayısı' });
    expect(select).toHaveValue('3');
    expect(reportApi.getSamplePapers).toHaveBeenLastCalledWith('e1', 3);
    expect(screen.getAllByRole('option')).toHaveLength(10);
    await user.selectOptions(select, '5');
    await waitFor(() => expect(reportApi.getSamplePapers).toHaveBeenLastCalledWith('e1', 5));
    await user.click(screen.getByRole('button', { name: 'Excel İndir' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('samplePapers', 'e1', 'xlsx', { perGroup: 5, anonymous: true });
    await user.click(screen.getByRole('button', { name: 'Optik Görünümlü PDF' }));
    expect(examApi.downloadReport).toHaveBeenLastCalledWith('samplePapersOptical', 'e1', 'pdf', { perGroup: 5, anonymous: true });
  });

  it('R6_GroupHeadingsShowStudentCountPerGroup', async () => {
    const paper = samples.papers[0];
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue({
      ...samples,
      papers: [
        { ...paper, studentNumber: '2001' },
        { ...paper, studentNumber: '2002' },
        { ...paper, level: 'Ortanca', studentNumber: '2003' },
        { ...paper, level: 'En düşük', studentNumber: '2004' },
      ],
    });
    renderSamples();
    expect(await screen.findByRole('heading', { name: 'En yüksek (2)' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Ortanca (1)' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'En düşük (1)' })).toBeInTheDocument();
  });

  it('R6_ShortfallWarningIsShownOnlyWhenReturned', async () => {
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue({ ...samples, warning: 'İstenen öğrenci sayısı karşılanamadı: test.' });
    renderSamples();
    expect(await screen.findByRole('alert')).toHaveTextContent('İstenen öğrenci sayısı karşılanamadı');
  });

  it('R6_NoWarningWhenCountIsMet', async () => {
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue(samples);
    renderSamples();
    await screen.findByText(/2001 — Ayşe Işık/);
    expect(screen.queryByText(/karşılanamadı/)).not.toBeInTheDocument();
  });

  it('Y5_19_NoGradedStudentShowsMessage', async () => {
    vi.mocked(reportApi.getSamplePapers).mockResolvedValue({ ...samples, papers: [], message: 'Notlandırılmış öğrenci bulunmuyor.' });
    renderSamples();
    expect(await screen.findByText('Notlandırılmış öğrenci bulunmuyor.')).toBeInTheDocument();
  });
});
