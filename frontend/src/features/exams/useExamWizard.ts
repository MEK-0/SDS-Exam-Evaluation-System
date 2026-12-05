// Sınavın değerlendirme türünü ve buna göre sihirbaz adımlarını belirler.
import { useSearchParams } from 'react-router-dom';
import { useExam } from '../../hooks/useExams';
import type { EvaluationType } from '../../types/api';
import { stepsFor } from './wizardSteps';

export function useExamWizard(examId: string) {
  const [searchParams] = useSearchParams();
  const examQuery = useExam(examId);
  const fallback: EvaluationType = searchParams.get('mode') === 'open-ended' ? 'OpenEnded' : 'MultipleChoice';
  const evaluationType = examQuery.data?.evaluationType ?? fallback;
  return {
    evaluationType,
    isMixed: evaluationType === 'Mixed',
    isOpenEnded: evaluationType === 'OpenEnded',
    isCompleted: examQuery.data?.status === 'Completed',
    isLoading: examQuery.isLoading,
    steps: stepsFor(evaluationType),
  };
}
