/* Sihirbaz adımında önceki adım tamamlanmadıysa kullanıcıyı tamamlanmamış ilk adıma yönlendirir. */
import type { ReactNode } from 'react';
import { Navigate, useParams, useSearchParams } from 'react-router-dom';
import { LoadingState } from '../../components/ui/State';
import { useAnswerKey, useGrades, useImportPreview, useMatching, useQuestionScores } from '../../hooks/useExams';
import type { QuestionScoreSheet } from '../../types/api';
import { useExamWizard } from './useExamWizard';

type CheckState = 'loading' | 'complete' | 'incomplete' | 'error';

function openScoresComplete(sheet: QuestionScoreSheet | undefined): boolean {
  if (!sheet) return false;
  if (sheet.isFinalized) return true;
  return sheet.conflictCount === 0 && sheet.students.every(row => row.hasOpticalRecord !== true || row.isEntryComplete);
}

function toState(isLoading: boolean, isError: boolean, complete: boolean): CheckState {
  if (isLoading) return 'loading';
  if (isError) return 'error';
  return complete ? 'complete' : 'incomplete';
}

export function WizardStepGuard({ step, children }: { step: 2 | 3 | 4 | 5; children: ReactNode }) {
  const [searchParams] = useSearchParams();
  const { courseId = '', examType = '' } = useParams();
  const examId = searchParams.get('examId') ?? '';
  const wizard = useExamWizard(examId);
  const skip = searchParams.get('mode') === 'open-ended' || !examId || wizard.isOpenEnded;
  const active = !skip && !wizard.isLoading;
  const importQuery = useImportPreview(active ? examId : '');
  const importDone = importQuery.data ? Boolean(importQuery.data.opticalFileName) && importQuery.data.classListFileNames.length > 0 : false;
  const keyQuery = useAnswerKey(active && step >= 3 && importDone ? examId : '');
  const matchingQuery = useMatching(active && step >= 4 && importDone && keyQuery.data?.isComplete ? examId : '');
  const gradesEnabled = active && step >= 5 && importDone && keyQuery.data?.isComplete && matchingQuery.data?.summary.isConfirmed;
  const scoresQuery = useQuestionScores(gradesEnabled && wizard.isMixed ? examId : '');
  const gradesQuery = useGrades(gradesEnabled ? examId : '');
  if (skip) return <>{children}</>;
  if (wizard.isLoading) return <LoadingState label="Sınav adımları kontrol ediliyor..." />;

  const checks = [
    { path: 'new', state: toState(importQuery.isLoading, importQuery.isError, importDone) },
    { path: 'answer-key', state: toState(keyQuery.isLoading, keyQuery.isError, Boolean(keyQuery.data?.isComplete)) },
    { path: 'matching', state: toState(matchingQuery.isLoading, matchingQuery.isError, Boolean(matchingQuery.data?.summary.isConfirmed)) },
    { path: 'grades', state: toState(gradesQuery.isLoading, gradesQuery.isError, Boolean(gradesQuery.data?.calculatedAt)) },
  ].slice(0, step - 1);
  if (wizard.isMixed && step === 5) {
    checks.splice(3, 0, { path: 'open-scores', state: toState(scoresQuery.isLoading, scoresQuery.isError, openScoresComplete(scoresQuery.data)) });
  }
  for (const check of checks) {
    if (check.state === 'loading') return <LoadingState label="Sınav adımları kontrol ediliyor..." />;
    if (check.state === 'error') return <>{children}</>;
    if (check.state === 'incomplete') {
      return <Navigate replace to={`/course/${courseId}/exam/${examType}/${check.path}?examId=${examId}`} />;
    }
  }
  return <>{children}</>;
}
