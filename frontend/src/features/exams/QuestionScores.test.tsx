// Ham not, devamsız düzeltme, soru azami puanları ve soru soru puan ızgarası davranışlarını doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../services/apiError';
import * as examApi from '../../services/examApi';
import type { GradeRow, GradesResponse, OpenEndedSettings, QuestionScoreSheet, StudentScoreRow } from '../../types/api';
import { GradeEditingPage } from './GradeEditingPage';
import { OpenEndedExamPage } from './OpenEndedExamPage';
import { distributeEqually } from './questionScoreState';

vi.mock('../../services/examApi', () => ({
  getExam: vi.fn(),
  getGrades: vi.fn(),
  saveOpenEndedGrade: vi.fn(),
  importOpenEndedGrades: vi.fn(),
  getOpenEndedSettings: vi.fn(),
  saveOpenEndedSettings: vi.fn(),
  getQuestionScores: vi.fn(),
  saveQuestionScores: vi.fn(),
  downloadQuestionScoreTemplate: vi.fn(),
}));

function gradeRow(overrides: Partial<GradeRow>): GradeRow {
  return { resultId: 'r1', importedStudentId: 's1', studentNumber: '2001', studentName: 'Ali Veli', rawScore: 40, adjustedScore: 85, adjustmentAmount: 5, projectScore: null, status: 'Graded', updatedAt: '2026-01-01T00:00:00Z', letterGrade: 'BA', scaledScore: 80, isManuallyAdjusted: false, ...overrides };
}

function grades(rows: GradeRow[], isFinalized = false): GradesResponse {
  return {
    rows,
    summary: { totalStudentCount: rows.length, gradedStudentCount: rows.length, absentStudentCount: 0, averageScore: 85, medianScore: 85, standardDeviation: 0, highestScore: 85, lowestScore: 85 },
    calculatedAt: '2026-01-01T00:00:00Z',
    pendingCancellationSuggestionCount: 0,
    maximumScore: 50,
    manuallyAdjustedStudentIds: [],
    isFinalized,
    finalizedAt: isFinalized ? '2026-02-01T00:00:00Z' : null,
  };
}

const settings: OpenEndedSettings = { examId: 'e1', questionCount: 2, maximumScore: 50, updatedAt: '2026-01-01T00:00:00Z', questionPoints: [20, 30] };

function scoreRow(overrides: Partial<StudentScoreRow>): StudentScoreRow {
  return {
    importedStudentId: 's1',
    studentNumber: '2001',
    studentName: 'Ali Veli',
    status: 'Incomplete',
    scores: [{ questionNumber: 1, points: 10 }, { questionNumber: 2, points: null }],
    enteredTotal: 10,
    rawScore: null,
    adjustedScore: null,
    isEntryComplete: false,
    hasOpticalRecord: null,
    hasConflict: false,
    opticalScore: null,
    ...overrides,
  };
}

const sheet: QuestionScoreSheet = {
  examId: 'e1',
  maximumScore: 50,
  isFinalized: false,
  questions: [{ questionNumber: 1, maximumPoints: 20 }, { questionNumber: 2, maximumPoints: 30 }],
  students: [scoreRow({})],
  conflictCount: 0,
};

function renderAt(path: string) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/new" element={<OpenEndedExamPage />} />
          <Route path="/course/:courseId/exam/:examType/grades" element={<GradeEditingPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const step = (number: number) => `/course/c1/exam/final/new?examId=e1&mode=open-ended&step=${number}`;

async function confirmReason(user: ReturnType<typeof userEvent.setup>) {
  const dialog = within(await screen.findByRole('dialog', { name: 'Not Değişikliği Gerekçesi' }));
  await user.type(dialog.getByLabelText('Gerekçe'), 'Kağıt okundu');
  await user.click(dialog.getByRole('button', { name: 'Kaydet' }));
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getGrades).mockResolvedValue(grades([gradeRow({})]));
  vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet);
});

describe('Ham not ve devamsız düzeltme', () => {
  it('Y3_16_K7_RawScoreFieldShowsRawAndBonusedRowIsNotResent', async () => {
    vi.mocked(examApi.getOpenEndedSettings).mockResolvedValue({ ...settings, questionPoints: null });
    const user = userEvent.setup();
    renderAt(step(3));
    expect(await screen.findByLabelText('2001 ham not')).toHaveValue('40');
    expect(screen.getByRole('cell', { name: '85' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  });

  it('Y3_22_H19_AbsentStudentOfCompletedExamCanBeGradedWithReason', async () => {
    vi.mocked(examApi.getOpenEndedSettings).mockResolvedValue({ ...settings, questionPoints: null });
    const absent = gradeRow({ status: 'Absent', rawScore: null, adjustedScore: null, scaledScore: null, adjustmentAmount: 0 });
    vi.mocked(examApi.getGrades).mockResolvedValue(grades([absent], true));
    vi.mocked(examApi.saveOpenEndedGrade).mockResolvedValue(grades([gradeRow({})], true));
    const user = userEvent.setup();
    renderAt('/course/c1/exam/final/grades?examId=e1&mode=open-ended');
    await user.type(await screen.findByLabelText('2001 ham puan'), '35');
    await user.tab();
    await confirmReason(user);
    await waitFor(() => expect(examApi.saveOpenEndedGrade).toHaveBeenCalledWith('e1', 's1', 35, false, 'Kağıt okundu'));
  });

  it('Y2_20_QuestionScoredExamHasReadOnlyRawScoreOnGradeEditing', async () => {
    vi.mocked(examApi.getOpenEndedSettings).mockResolvedValue(settings);
    renderAt('/course/c1/exam/final/grades?examId=e1&mode=open-ended');
    expect(await screen.findByText('Bu sınavda ham puan soru puanlarından hesaplanır.')).toBeInTheDocument();
    expect(screen.queryByLabelText('2001 ham puan')).not.toBeInTheDocument();
  });
});

describe('Soru azami puanları', () => {
  it('Y2_20_EqualDistributionGivesRemainderToLastQuestion', () => {
    expect(distributeEqually(100, 3)).toEqual([33.33, 33.33, 33.34]);
  });

  it('Y2_20_NewSettingsSendEqualDistributionFlag', async () => {
    vi.mocked(examApi.getOpenEndedSettings).mockRejectedValue(new ApiError('bulunamadı', [], 404));
    vi.mocked(examApi.saveOpenEndedSettings).mockResolvedValue(settings);
    const user = userEvent.setup();
    renderAt(step(2));
    expect(await screen.findByTestId('points-total')).toHaveTextContent('Toplam: 100 / 100');
    await user.click(screen.getByRole('button', { name: 'Kaydet ve İleri' }));
    await waitFor(() => expect(examApi.saveOpenEndedSettings).toHaveBeenCalledWith('e1', { questionCount: 10, maximumScore: 100, distributeEqually: true }));
  });

  it('Y2_20_WrongTotalBlocksSaveAndScoreResetNeedsApproval', async () => {
    vi.mocked(examApi.getOpenEndedSettings).mockResolvedValue(settings);
    vi.mocked(examApi.saveOpenEndedSettings)
      .mockRejectedValueOnce(new ApiError('silinecek', [], 409, { enteredStudentCount: 3 }))
      .mockResolvedValue(settings);
    const user = userEvent.setup();
    renderAt(step(2));
    const first = await screen.findByLabelText('Soru 1 azami puanı');
    await user.clear(first);
    await user.type(first, '15');
    expect(screen.getByRole('button', { name: 'Kaydet ve İleri' })).toBeDisabled();
    const second = screen.getByLabelText('Soru 2 azami puanı');
    await user.clear(second);
    await user.type(second, '35');
    await user.click(screen.getByRole('button', { name: 'Kaydet ve İleri' }));
    const dialog = within(await screen.findByRole('dialog'));
    expect(dialog.getByText(/3 öğrencinin girilmiş puanı silinecek/)).toBeInTheDocument();
    await user.click(dialog.getByRole('button', { name: 'Puanları Sil ve Kaydet' }));
    await waitFor(() => expect(examApi.saveOpenEndedSettings).toHaveBeenLastCalledWith('e1', { questionCount: 2, maximumScore: 50, questionPoints: [15, 35], confirmScoreReset: true }));
  });

  it('Y2_20_LegacyExamWithoutQuestionPointsSavesWithoutPoints', async () => {
    vi.mocked(examApi.getOpenEndedSettings).mockResolvedValue({ ...settings, questionPoints: null });
    vi.mocked(examApi.saveOpenEndedSettings).mockResolvedValue(settings);
    const user = userEvent.setup();
    renderAt(step(2));
    expect(await screen.findByText(/toplam not girişi kullanılmaya devam eder/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet ve İleri' }));
    await waitFor(() => expect(examApi.saveOpenEndedSettings).toHaveBeenCalledWith('e1', { questionCount: 2, maximumScore: 50 }));
  });
});

describe('Soru soru puan ızgarası', () => {
  beforeEach(() => {
    vi.mocked(examApi.getOpenEndedSettings).mockResolvedValue(settings);
  });

  it('Y2_20_GridShowsIncompleteAndSendsOnlyChangedCellsWithReason', async () => {
    vi.mocked(examApi.saveQuestionScores).mockResolvedValue(sheet);
    const user = userEvent.setup();
    renderAt(step(3));
    expect(await screen.findByText('Eksik giriş')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Puanları Kaydet/ })).toBeDisabled();
    await user.type(screen.getByLabelText('2001 S2 puanı'), '25');
    await user.click(screen.getByRole('button', { name: 'Puanları Kaydet (1 öğrenci)' }));
    await confirmReason(user);
    await waitFor(() => expect(examApi.saveQuestionScores).toHaveBeenCalledWith('e1', {
      students: [{ importedStudentId: 's1', scores: [{ questionNumber: 2, points: 25 }] }],
      reason: 'Kağıt okundu',
    }));
  });

  it('Y2_20_ScoreAboveQuestionMaximumBlocksSave', async () => {
    const user = userEvent.setup();
    renderAt(step(3));
    await user.type(await screen.findByLabelText('2001 S2 puanı'), '31');
    expect(screen.getByRole('alert')).toHaveTextContent('1 hücrede geçersiz puan var.');
    expect(screen.getByRole('button', { name: /Puanları Kaydet/ })).toBeDisabled();
  });

  it('Y2_20_BulkImportListsRowAndQuestionIssues', async () => {
    vi.mocked(examApi.importOpenEndedGrades).mockResolvedValue({ grades: grades([]), importedCount: 1, issues: ['3. satır, S2: Puan sayı olmalıdır.'] });
    const user = userEvent.setup();
    const { container } = renderAt(step(3));
    await screen.findByText('Ali Veli');
    await user.upload(container.querySelector('input[type="file"]') as HTMLInputElement, new File(['x'], 'puan.xlsx'));
    expect(await screen.findByText('3. satır, S2: Puan sayı olmalıdır.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Excel Şablonu İndir' })).toBeInTheDocument();
  });

  it('Y2_20_AbsentCanBeMarkedFromGrid', async () => {
    vi.mocked(examApi.saveOpenEndedGrade).mockResolvedValue(grades([]));
    const user = userEvent.setup();
    renderAt(step(3));
    await user.click(await screen.findByRole('button', { name: 'Girmedi işaretle' }));
    await confirmReason(user);
    await waitFor(() => expect(examApi.saveOpenEndedGrade).toHaveBeenCalledWith('e1', 's1', null, true, 'Kağıt okundu'));
  });
});
