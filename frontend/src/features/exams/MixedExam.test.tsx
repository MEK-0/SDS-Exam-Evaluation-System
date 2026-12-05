// Karma sınav sihirbazı, açık uçlu soru tanımı, puan uyarıları, hesaplama ve rapor davranışlarını doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactElement } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { AnalysisResponse, AnswerKey, Exam, GradesResponse, ImportPreview, LearningOutcomePage, MatchingResponse, QuestionScoreSheet } from '../../types/api';
import { AnalysisPage } from '../analysis/AnalysisPage';
import { AnswerKeyPage } from './AnswerKeyPage';
import { GradeEditingPage } from './GradeEditingPage';
import { LearningOutcomePlaceholderPage } from './LearningOutcomePlaceholderPage';
import { StudentMatchingPage } from './StudentMatchingPage';
import { MixedOpenScoresPage } from './MixedOpenScoresPage';
import { WizardStepGuard } from './WizardStepGuard';

vi.mock('../../services/examApi', () => ({
  getExam: vi.fn(),
  getImportPreview: vi.fn(),
  getAnswerKey: vi.fn(),
  getAnswerKeyVersions: vi.fn(),
  getOpticalRecords: vi.fn(),
  updateAnswerKey: vi.fn(),
  getMatching: vi.fn(),
  removeManualMatch: vi.fn(),
  getGrades: vi.fn(),
  calculateGrades: vi.fn(),
  getQuestionScores: vi.fn(),
  saveQuestionScores: vi.fn(),
  getLearningOutcomePage: vi.fn(),
  getCancellationSuggestions: vi.fn(),
  getAnalysis: vi.fn(),
}));
vi.mock('recharts', () => ({
  ResponsiveContainer: () => null,
  Bar: () => null,
  BarChart: () => null,
  CartesianGrid: () => null,
  Tooltip: () => null,
  XAxis: () => null,
  YAxis: () => null,
}));

const exam: Exam = { id: 'e1', courseId: 'c1', examType: 'Final', evaluationType: 'Mixed', status: 'Draft', createdAt: '2026-01-01T00:00:00Z', opticalTemplateId: 't1', opticalTemplateName: 'Şablon', opticalTemplateVersionId: 'v1', opticalTemplateVersionNo: 1 };

const answerKey: AnswerKey = {
  id: 'k1',
  examId: 'e1',
  maximumScore: 100,
  questionCount: 1,
  dynamicScoring: true,
  allowMultipleAnswers: false,
  cancelledQuestionPolicy: 'ExcludeFromTotal',
  status: 'Validated',
  updatedAt: '2026-01-01T00:00:00Z',
  isComplete: true,
  questions: [{ id: 'q1', canonicalQuestionNumber: 1, points: 60, status: 'Active', source: 'Optical' }],
  booklets: [{ id: 'b1', bookletCode: 'A', questionCount: 1, questions: [{ id: 'bq1', examQuestionId: 'q1', examQuestionNumber: 1, displayQuestionNumber: 1, acceptedAnswers: ['A'], points: 60, status: 'Active', cancellationPolicy: 'AwardFullPoints' }] }],
  validationIssues: [],
  cancellationSuggestions: [],
  pendingCancellationSuggestionCount: 0,
  droppedOutcomeLinkCount: 0,
  manualQuestions: [{ questionNumber: 2, points: 40 }],
};

const sheet: QuestionScoreSheet = {
  examId: 'e1',
  maximumScore: 100,
  isFinalized: false,
  questions: [{ questionNumber: 2, maximumPoints: 40 }],
  students: [
    { importedStudentId: 's1', studentNumber: '2001', studentName: 'Ali Veli', status: 'NotEntered', scores: [{ questionNumber: 2, points: 30 }], enteredTotal: 30, rawScore: null, adjustedScore: null, isEntryComplete: true, hasOpticalRecord: false, hasConflict: true, opticalScore: null },
    { importedStudentId: 's2', studentNumber: '2002', studentName: 'Ayşe Kaya', status: 'Incomplete', scores: [{ questionNumber: 2, points: null }], enteredTotal: 0, rawScore: null, adjustedScore: null, isEntryComplete: false, hasOpticalRecord: true, hasConflict: false, opticalScore: null },
  ],
  conflictCount: 1,
};

const grades: GradesResponse = {
  rows: [
    { resultId: 'r1', importedStudentId: 's1', studentNumber: '2001', studentName: 'Ali Veli', rawScore: null, adjustedScore: null, adjustmentAmount: 0, projectScore: null, status: 'Absent', updatedAt: '2026-01-01T00:00:00Z', letterGrade: null, scaledScore: null, isManuallyAdjusted: false },
    { resultId: 'r2', importedStudentId: 's2', studentNumber: '2002', studentName: 'Ayşe Kaya', rawScore: null, adjustedScore: null, adjustmentAmount: 0, projectScore: null, status: 'Incomplete', updatedAt: '2026-01-01T00:00:00Z', letterGrade: null, scaledScore: null, isManuallyAdjusted: false },
  ],
  summary: { totalStudentCount: 2, gradedStudentCount: 0, absentStudentCount: 1, averageScore: null, medianScore: null, standardDeviation: null, highestScore: null, lowestScore: null },
  calculatedAt: '2026-01-01T00:00:00Z',
  pendingCancellationSuggestionCount: 0,
  maximumScore: 100,
  manuallyAdjustedStudentIds: [],
  isFinalized: false,
  finalizedAt: null,
  manualScoreConflictStudentIds: ['s1'],
};

function renderAt(path: string, route: string, element: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route path={route} element={element} />
          <Route path="/course/:courseId/exam/:examType/open-scores" element={<p>Açık uçlu puan adımı</p>} />
          <Route path="/course/:courseId/exam/:examType/matching" element={<p>Eşleştirme adımı</p>} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

const examRoute = (page: string) => `/course/:courseId/exam/:examType/${page}`;
const examPath = (page: string) => `/course/c1/exam/final/${page}?examId=e1`;

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getExam).mockResolvedValue(exam);
  vi.mocked(examApi.getImportPreview).mockResolvedValue({ opticalFileName: 'optik.txt', classListFileNames: ['liste.xlsx'] } as ImportPreview);
  vi.mocked(examApi.getAnswerKey).mockResolvedValue(answerKey);
  vi.mocked(examApi.getAnswerKeyVersions).mockResolvedValue([]);
  vi.mocked(examApi.getOpticalRecords).mockResolvedValue([]);
  vi.mocked(examApi.getMatching).mockResolvedValue({ summary: { isConfirmed: true } } as MatchingResponse);
  vi.mocked(examApi.getGrades).mockResolvedValue(grades);
  vi.mocked(examApi.calculateGrades).mockResolvedValue(grades);
  vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet);
});

describe('Karma sınav', () => {
  it('Y1_3_K24_OutcomeStepRedirectsToOpenScoresWhileEntriesMissing', async () => {
    renderAt(examPath('learning-outcomes'), examRoute('learning-outcomes'), <WizardStepGuard step={5}><p>Öğrenme adımı</p></WizardStepGuard>);
    expect(await screen.findByText('Açık uçlu puan adımı')).toBeInTheDocument();
    expect(screen.queryByText('Öğrenme adımı')).not.toBeInTheDocument();
  });

  it('Y3_1_K24_OpenScoresStepShowsSixStepsWarningsAndBothSolutions', async () => {
    vi.mocked(examApi.saveQuestionScores).mockResolvedValue(sheet);
    const user = userEvent.setup();
    renderAt(examPath('open-scores-page'), examRoute('open-scores-page'), <MixedOpenScoresPage />);
    expect(await screen.findByText('1 öğrenci optikte kayıtlı değil ama açık uçlu puanı var.')).toBeInTheDocument();
    const steps = within(screen.getByRole('navigation', { name: 'Sınav oluşturma adımları' })).getAllByRole('listitem');
    expect(steps).toHaveLength(6);
    expect(steps[3]).toHaveTextContent('Açık Uçlu Puanlar');
    expect(screen.getByText('1 öğrencinin puan girişi eksik. Eksik giriş varken sınav tamamlanamaz.')).toBeInTheDocument();
    expect(screen.getByText('Optikte kayıt yok')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Bu Öğrencilerin Puanlarını Sil' }));
    const dialog = within(await screen.findByRole('dialog'));
    await user.type(dialog.getByLabelText('Gerekçe'), 'Sınava girmedi');
    await user.click(dialog.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(examApi.saveQuestionScores).toHaveBeenCalledWith('e1', {
      students: [{ importedStudentId: 's1', scores: [{ questionNumber: 2, points: null }] }],
      reason: 'Sınava girmedi',
    }));
    await user.click(screen.getByRole('button', { name: 'Eşleştirmeye Dön' }));
    expect(await screen.findByText('Eşleştirme adımı')).toBeInTheDocument();
  });

  it('Y3_16_K24_DraftGradeStepRecalculatesEveryEntryAndShowsConflicts', async () => {
    renderAt(examPath('grades'), examRoute('grades'), <GradeEditingPage />);
    expect(await screen.findByText(/1 öğrenci optikte kayıtlı değil/)).toBeInTheDocument();
    expect(examApi.calculateGrades).toHaveBeenCalledTimes(1);
    expect(screen.getByText('Eksik giriş')).toBeInTheDocument();
    expect(screen.getByLabelText('2002 nihai not')).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Eşleştirmeye Dön' })).toBeInTheDocument();
  });

  it('Y1_3_K24_AnswerKeySendsManualQuestionsSeparatelyAndConfirmsReset', async () => {
    const { ApiError } = await import('../../services/apiError');
    vi.mocked(examApi.updateAnswerKey)
      .mockRejectedValueOnce(new ApiError('silinecek', [], 409, { enteredStudentCount: 2 }))
      .mockResolvedValue(answerKey);
    const user = userEvent.setup();
    renderAt(examPath('answer-key'), examRoute('answer-key'), <AnswerKeyPage />);
    const open = await screen.findByLabelText('Soru 2 azami puanı');
    await user.clear(open);
    await user.type(open, '30');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    const dialog = within(await screen.findByRole('dialog'));
    await user.click(dialog.getByRole('button', { name: 'Puanları Sil ve Kaydet' }));
    await waitFor(() => expect(examApi.updateAnswerKey).toHaveBeenCalledTimes(2));
    const input = vi.mocked(examApi.updateAnswerKey).mock.calls[1][1];
    expect(input.maximumScore).toBe(100);
    expect(input.manualQuestions).toEqual([{ points: 30 }]);
    expect(input.confirmScoreReset).toBe(true);
    expect(input.questions).toEqual([{ canonicalQuestionNumber: 1, points: 70, status: 'Active' }]);
  });

  it('Y3_1_K24_BookletMappingUsesOnlyOpticalQuestions', async () => {
    const page: LearningOutcomePage = {
      outcomes: [],
      bookletMappings: [{ referenceBookletCode: 'A', bookletCode: 'B', items: [] }],
      questionMappings: [],
      questionCount: 3,
      isMultipleChoice: true,
      isComplete: false,
      opticalQuestionCount: 2,
    };
    vi.mocked(examApi.getLearningOutcomePage).mockResolvedValue(page);
    vi.mocked(examApi.getCancellationSuggestions).mockResolvedValue({ items: [], pendingCount: 0 });
    renderAt(examPath('learning-outcomes'), examRoute('learning-outcomes'), <LearningOutcomePlaceholderPage />);
    expect(await screen.findByText('B Kitapçık')).toBeInTheDocument();
    expect(screen.getAllByRole('combobox')).toHaveLength(2);
  });

  it('Y3_1_K24_AnalysisShowsMixedFormatAndBothSectionsOfStudent', async () => {
    const analysis: AnalysisResponse = {
      summary: { totalStudents: 1, participatingStudents: 1, average: 75, median: 75, standardDeviation: 0, minimum: 75, maximum: 75, successRate: null, successThreshold: null, successMessage: null },
      general: { courseCode: 'BLM101', courseName: 'Ders', examType: 'Final', examFormat: 'Karma', questionCount: 2, maximumScore: 100 },
      students: [],
      selectedStudent: { studentId: 's1', studentNumber: '2001', studentName: 'Ali Veli', status: 'Değerlendirildi', bookletCode: 'A', rawScore: 75, adjustedScore: 75, correctCount: 1, wrongCount: 0, blankCount: 0, questions: [{ questionNumber: 1, studentAnswer: 'A', acceptedAnswer: 'A', isCorrect: true, isBlank: false }], manualQuestions: [{ questionNumber: 2, points: 30, maximumPoints: 40 }], opticalScore: 45, manualScore: 30 },
      scoreDistribution: [],
      questions: [{ questionNumber: 2, successRate: 75, correctCount: 0, participatingCount: 1, maximumPoints: 40, averageScore: 30 }],
      choices: [],
      learningOutcomes: [],
    };
    vi.mocked(examApi.getAnalysis).mockResolvedValue(analysis);
    renderAt('/course/c1/analysis/e1', '/course/:courseId/analysis/:examId', <AnalysisPage />);
    expect(await screen.findByText('Karma')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Açık Uçlu Sorular' })).toBeInTheDocument();
    expect(screen.getByText('Ort. 30 / 40')).toBeInTheDocument();
    expect(screen.getByRole('columnheader', { name: 'Öğrenci cevabı' })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'Şık Bazlı Seçenek Dağılımı' })).toBeInTheDocument();
  });

  it('Y3_1_K24_ResolvedMatchingCanReopenAbsentDecisionAndContinuesToOpenScores', async () => {
    const matching: MatchingResponse = {
      summary: { totalClassListCount: 1, totalOpticalRecordCount: 0, exactMatchCount: 0, normalizedMatchCount: 0, manualMatchCount: 0, unmatchedStudentCount: 0, unmatchedOpticalRecordCount: 0, conflictCount: 0, isCalculated: true, isConfirmed: true, canConfirm: true, suggestedMatchCount: 0, absentSuggestionCount: 0, invalidOpticalCount: 0 },
      records: [{ matchId: 'm1', importedStudentId: 's1', opticalExamRecordId: null, studentNumber: '2001', studentName: 'Ali Veli', opticalStudentNumber: '', opticalStudentName: '', bookletType: '', matchType: 'Manual', status: 'Absent', isAbsent: true, issue: null, isInvalidOptical: false }],
      updatedAt: null,
      suggestions: [],
    };
    vi.mocked(examApi.getMatching).mockResolvedValue(matching);
    vi.mocked(examApi.removeManualMatch).mockResolvedValue(matching);
    const user = userEvent.setup();
    renderAt(examPath('matching-page'), examRoute('matching-page'), <StudentMatchingPage />);
    await user.click(await screen.findByRole('button', { name: 'Kayıtları Düzenle' }));
    await user.click(screen.getByRole('button', { name: 'Geri al' }));
    await waitFor(() => expect(examApi.removeManualMatch).toHaveBeenCalledWith('e1', 'm1'));
    await user.click(screen.getByRole('button', { name: 'İleri' }));
    expect(await screen.findByText('Açık uçlu puan adımı')).toBeInTheDocument();
  });
});
