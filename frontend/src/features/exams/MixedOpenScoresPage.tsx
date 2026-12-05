// Karma sınavın Açık Uçlu Puanlar adımını sunar.
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { QuestionScoreGrid } from './QuestionScoreGrid';
import { useExamWizard } from './useExamWizard';
import { mixedSteps } from './wizardSteps';

export function MixedOpenScoresPage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { courseId = '', examType = '' } = useParams();
  const examId = searchParams.get('examId') ?? '';
  const wizard = useExamWizard(examId);
  const go = (path: string) => navigate(`/course/${courseId}/exam/${examType}/${path}?examId=${examId}`);

  if (wizard.isLoading) return <LoadingState label="Sınav bilgisi yükleniyor..." />;
  if (!wizard.isMixed) {
    return (
      <Card className="p-6">
        <p className="text-sm text-amber-800">Açık Uçlu Puanlar adımı yalnızca karma sınavlarda kullanılır. Sınav bilgisi alınamadıysa sayfayı yenileyin.</p>
        <Button className="mt-4" variant="secondary" onClick={() => navigate(`/course/${courseId}`)}>Derse Geri Dön</Button>
      </Card>
    );
  }

  return (
    <div className="grid min-w-0 grid-cols-1 gap-7">
      <StepIndicator steps={mixedSteps} currentStep={4} />
      <QuestionScoreGrid examId={examId} title="Açık Uçlu Puanlar" mixed onBackToMatching={() => go('matching')} />
      <div className="flex flex-wrap items-center justify-between gap-3">
        <Button variant="secondary" onClick={() => go('matching')}>Geri</Button>
        <Button onClick={() => go('grades')}>İleri</Button>
      </div>
    </div>
  );
}
