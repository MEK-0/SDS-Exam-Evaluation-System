// Kapalı ve arşiv dönemde yazma denetimlerinin pasifleştirilmesini ve açıklama metnini doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactNode } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { CoursePage } from '../courses/CoursePage';
import { authStore } from '../../services/authStore';
import * as courseApi from '../../services/courseApi';
import * as examApi from '../../services/examApi';
import * as organizationApi from '../../services/organizationApi';
import { dean, instructor } from '../../test/authUsers';
import type { AssessmentPlan, Course, GradesResponse, ImportPreview, MatchingResponse, QuestionScoreSheet, StudentScoreRow, TermStatus } from '../../types/api';
import { GradeEditingPage } from './GradeEditingPage';
import { OpenEndedExamPage } from './OpenEndedExamPage';
import { QuestionScoreGrid } from './QuestionScoreGrid';
import { StudentMatchingPage } from './StudentMatchingPage';
import { TermLockNotice } from './TermLockNotice';

vi.mock('../courses/AssessmentPlanPanel', () => ({ AssessmentPlanPanel: () => null }));
vi.mock('../courses/AssistantsPanel', () => ({ AssistantsPanel: () => null }));
vi.mock('../../services/courseApi', () => ({ getCourse: vi.fn(), getAssessmentPlan: vi.fn() }));
vi.mock('../../services/organizationApi', () => ({ getOrganization: vi.fn() }));
vi.mock('../../services/examApi', () => ({
  getExam: vi.fn(),
  getGrades: vi.fn(),
  calculateGrades: vi.fn(),
  getQuestionScores: vi.fn(),
  getImportPreview: vi.fn(),
  getQuestionPapers: vi.fn(),
  getMatching: vi.fn(),
  runMatching: vi.fn(),
  getExams: vi.fn(),
}));

function setTerm(status: TermStatus) {
  vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({ courseId: 'c1', isLocked: status !== 'Open' } as AssessmentPlan);
  vi.mocked(courseApi.getCourse).mockResolvedValue({ id: 'c1', termId: 'term1' } as Course);
  vi.mocked(organizationApi.getOrganization).mockResolvedValue({
    faculties: [{
      id: 'f1',
      name: 'Fakülte',
      deans: [],
      departments: [],
      academicYears: [{ id: 'y1', name: '2026-2027', isActive: true, terms: [{ id: 'term1', academicYearId: 'y1', academicYear: '2026-2027', season: 'Fall', status }] }],
    }],
  });
}

function grades(isFinalized: boolean): GradesResponse {
  return {
    rows: [{ resultId: 'r1', importedStudentId: 's1', studentNumber: '2001', studentName: 'Ali Veli', rawScore: 80, adjustedScore: 80, adjustmentAmount: 0, projectScore: null, status: 'Graded', updatedAt: '2026-01-01T00:00:00Z', letterGrade: 'BA', scaledScore: 80, isManuallyAdjusted: false }],
    summary: { totalStudentCount: 1, gradedStudentCount: 1, absentStudentCount: 0, averageScore: 80, medianScore: 80, standardDeviation: 0, highestScore: 80, lowestScore: 80 },
    calculatedAt: '2026-01-01T00:00:00Z',
    pendingCancellationSuggestionCount: 0,
    maximumScore: 100,
    manuallyAdjustedStudentIds: [],
    isFinalized,
    finalizedAt: isFinalized ? '2026-02-01T00:00:00Z' : null,
  };
}

function absentRow(id: string, studentNumber: string, canRestoreOpticalScore: boolean): StudentScoreRow {
  return { importedStudentId: id, studentNumber, studentName: `Öğrenci ${studentNumber}`, status: 'Absent', scores: [{ questionNumber: 1, points: null }], enteredTotal: 0, rawScore: null, adjustedScore: null, isEntryComplete: false, hasOpticalRecord: false, hasConflict: false, opticalScore: null, canRestoreOpticalScore };
}

const sheet: QuestionScoreSheet = {
  examId: 'e1',
  maximumScore: 100,
  isFinalized: true,
  questions: [{ questionNumber: 1, maximumPoints: 20 }],
  students: [absentRow('s1', '2001', true), absentRow('s2', '2002', false)],
  conflictCount: 0,
};

function renderInCourse(element: ReactNode) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/Final/grades?examId=e1']}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/grades" element={element} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  authStore.setSession('t', dean());
});

afterEach(() => authStore.clear());

describe('dönem kilidi', () => {
  it.each<[TermStatus, string]>([['Closed', 'Dönem kapalı: yalnız tamamlanmış sınavda'], ['Archived', 'Dönem arşivlenmiş']])('H18_%sTermExplainsAllowedOperations', async (status, text) => {
    setTerm(status);
    renderInCourse(<TermLockNotice courseId="c1" />);
    expect(await screen.findByText(text, { exact: false })).toBeInTheDocument();
  });

  it('H18_CourseStaffSeesGenericLockMessage', async () => {
    authStore.setSession('t', instructor());
    setTerm('Closed');
    renderInCourse(<TermLockNotice courseId="c1" />);
    expect(await screen.findByText('Dönem kapalı ya da arşivlenmiş', { exact: false })).toBeInTheDocument();
    expect(organizationApi.getOrganization).not.toHaveBeenCalled();
  });

  it('H18_CourseStaffSeesArchivedControlsDisabled', async () => {
    authStore.setSession('t', instructor());
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({ courseId: 'c1', isLocked: true, termStatus: 'Archived' } as AssessmentPlan);
    vi.mocked(examApi.getGrades).mockResolvedValue(grades(true));
    renderInCourse(<GradeEditingPage />);
    await vi.waitFor(() => expect(screen.getByLabelText('2001 nihai not')).toBeDisabled());
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
    expect(organizationApi.getOrganization).not.toHaveBeenCalled();
  });

  it('H18_CourseStaffKeepsCorrectionInClosedTerm', async () => {
    authStore.setSession('t', instructor());
    vi.mocked(courseApi.getAssessmentPlan).mockResolvedValue({ courseId: 'c1', isLocked: true, termStatus: 'Closed' } as AssessmentPlan);
    vi.mocked(examApi.getGrades).mockResolvedValue(grades(true));
    renderInCourse(<GradeEditingPage />);
    expect(await screen.findByLabelText('2001 nihai not')).toBeEnabled();
    expect(organizationApi.getOrganization).not.toHaveBeenCalled();
  });

  it('H18_ClosedTermKeepsCorrectionOnCompletedExam', async () => {
    setTerm('Closed');
    vi.mocked(examApi.getGrades).mockResolvedValue(grades(true));
    renderInCourse(<GradeEditingPage />);
    expect(await screen.findByLabelText('2001 nihai not')).toBeEnabled();
    await vi.waitFor(() => expect(screen.getByRole('button', { name: /Proje Notları Yükle/ })).toBeDisabled());
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeEnabled();
  });

  it('H18_ArchivedTermDisablesEveryGradeControl', async () => {
    setTerm('Archived');
    vi.mocked(examApi.getGrades).mockResolvedValue(grades(true));
    renderInCourse(<GradeEditingPage />);
    await vi.waitFor(() => expect(screen.getByLabelText('2001 nihai not')).toBeDisabled());
    expect(screen.getByRole('button', { name: 'Kaydet' })).toBeDisabled();
    expect(screen.getByRole('button', { name: /Proje Notları Yükle/ })).toBeDisabled();
    expect(screen.getByRole('checkbox', { name: 'Notlandırılmış öğrencilerin tümünü seç' }).closest('table')?.querySelector('tbody input[type="checkbox"]')).toBeDisabled();
  });

  it('KK7_ClosedTermDraftExamIsNotRecalculatedOrEditable', async () => {
    setTerm('Closed');
    vi.mocked(examApi.getGrades).mockResolvedValue(grades(false));
    renderInCourse(<GradeEditingPage />);
    await vi.waitFor(() => expect(screen.getByLabelText('2001 nihai not')).toBeDisabled());
    expect(examApi.calculateGrades).not.toHaveBeenCalled();
  });

  it('KK7_ClosedTermDisablesClassListUpload', async () => {
    setTerm('Closed');
    vi.mocked(examApi.getImportPreview).mockRejectedValue(new Error('Yok'));
    renderInCourse(<OpenEndedExamPage />);
    await vi.waitFor(() => expect(screen.getByRole('button', { name: /Dosya Seç/ })).toBeDisabled());
  });

  it('H21_AbsentRowsTellWhetherOpticalScoreReturns', async () => {
    setTerm('Open');
    vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet);
    renderInCourse(<QuestionScoreGrid examId="e1" title="Açık Uçlu Puanlar" mixed />);
    expect(await screen.findByText('Notlandırılırsa optik puanı geri yüklenir.')).toBeInTheDocument();
    expect(screen.getByText('Optik kaydı yok; notlandırılırsa optik puanı 0 kalır.')).toBeInTheDocument();
    expect(screen.getByLabelText('2001 S1 puanı')).toBeEnabled();
  });

  it('H18_ArchivedTermDisablesQuestionScores', async () => {
    setTerm('Archived');
    vi.mocked(examApi.getQuestionScores).mockResolvedValue(sheet);
    renderInCourse(<QuestionScoreGrid examId="e1" title="Açık Uçlu Puanlar" mixed />);
    await vi.waitFor(() => expect(screen.getByLabelText('2001 S1 puanı')).toBeDisabled());
  });

  it('KK7_ClosedTermDoesNotStartMatching', async () => {
    setTerm('Closed');
    vi.mocked(examApi.getImportPreview).mockResolvedValue({ opticalFileName: 'optik.txt', classListFileNames: ['liste.xlsx'], invalidOpticalRecordCount: 0 } as ImportPreview);
    vi.mocked(examApi.getMatching).mockResolvedValue({ summary: { isCalculated: false, canConfirm: false, isConfirmed: false }, records: [], suggestions: [], updatedAt: null } as unknown as MatchingResponse);
    renderInCourse(<StudentMatchingPage />);
    expect(await screen.findByText('Eşleştirme çalıştırılmamış; dönem yazmaya kapalı olduğu için başlatılamaz.')).toBeInTheDocument();
    expect(examApi.runMatching).not.toHaveBeenCalled();
  });

  it('KK7_ClosedTermDisablesExamCreation', async () => {
    const user = userEvent.setup();
    setTerm('Closed');
    vi.mocked(courseApi.getCourse).mockResolvedValue({ id: 'c1', termId: 'term1', code: 'BLM101', name: 'Programlama', academicYear: '2026-2027', departmentId: 'd1', termEvaluationAvailable: true } as Course);
    vi.mocked(examApi.getExams).mockResolvedValue([]);
    renderInCourse(<CoursePage />);
    await user.click((await screen.findAllByRole('button', { name: /Sınav işlemleri/ }))[0]);
    await vi.waitFor(() => expect(screen.getByRole('menuitem', { name: 'Yeni Sınav Girişi' })).toBeDisabled());
  });
});
