/* Sihirbaz adımında önceki adım tamamlanmadıysa kullanıcıyı tamamlanmamış ilk adıma yönlendirir. */
import type { ReactNode } from 'react';
import { Navigate, useParams, useSearchParams } from 'react-router-dom';
import { LoadingState } from '../../components/ui/State';
import { useAnswerKey, useGrades, useImportPreview, useMatching } from '../../hooks/useExams';

type CheckState = 'loading' | 'complete' | 'incomplete' | 'error';

const stepPaths = ['new', 'answer-key', 'matching', 'grades'];

function toState(isLoading: boolean, isError: boolean, complete: boolean): CheckState {
  if (isLoading) return 'loading';
  if (isError) return 'error';
  return complete ? 'complete' : 'incomplete';
}

export function WizardStepGuard({ step, children }: { step: 2 | 3 | 4 | 5; children: ReactNode }) {
  const [searchParams] = useSearchParams();
  const { courseId = '', examType = '' } = useParams();
  const examId = searchParams.get('examId') ?? '';
  const skip = searchParams.get('mode') === 'open-ended' || !examId;
  const importQuery = useImportPreview(skip ? '' : examId);
  const importDone = importQuery.data ? Boolean(importQuery.data.opticalFileName) && importQuery.data.classListFileNames.length > 0 : false;
  const keyQuery = useAnswerKey(!skip && step >= 3 && importDone ? examId : '');
  const matchingQuery = useMatching(!skip && step >= 4 && importDone && keyQuery.data?.isComplete ? examId : '');
  const gradesEnabled = !skip && step >= 5 && importDone && keyQuery.data?.isComplete && matchingQuery.data?.summary.isConfirmed;
  const gradesQuery = useGrades(gradesEnabled ? examId : '');
  if (skip) return <>{children}</>;

  const checks: CheckState[] = [
    toState(importQuery.isLoading, importQuery.isError, importDone),
    toState(keyQuery.isLoading, keyQuery.isError, Boolean(keyQuery.data?.isComplete)),
    toState(matchingQuery.isLoading, matchingQuery.isError, Boolean(matchingQuery.data?.summary.isConfirmed)),
    toState(gradesQuery.isLoading, gradesQuery.isError, Boolean(gradesQuery.data?.calculatedAt)),
  ];
  for (let index = 0; index < step - 1; index += 1) {
    if (checks[index] === 'loading') return <LoadingState label="Sınav adımları kontrol ediliyor..." />;
    if (checks[index] === 'error') return <>{children}</>;
    if (checks[index] === 'incomplete') {
      return <Navigate replace to={`/course/${courseId}/exam/${examType}/${stepPaths[index]}?examId=${examId}`} />;
    }
  }
  return <>{children}</>;
}
