// Açık uçlu sınavın soru sayısı, maksimum puan ve soru azami puanı ayarlarını yönetir.
import { Save } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { LoadingState } from '../../components/ui/State';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { useOpenEndedSettings, useSaveOpenEndedSettings } from '../../hooks/useExams';
import { useTermLock } from '../../hooks/useTermLock';
import { ApiError, readScoreResetCount } from '../../services/apiError';
import type { SaveOpenEndedSettingsInput } from '../../types/api';
import { QuestionPointsEditor } from './QuestionPointsEditor';
import { distributeEqually, parseScore, sumPoints } from './questionScoreState';
import { useExamWizard } from './useExamWizard';
import { openEndedSteps } from './wizardSteps';

const maximumQuestionCount = 200;

export function OpenEndedSettingsStep({ examId, onBack, onNext }: { examId: string; onBack: () => void; onNext: () => void }) {
  const settings = useOpenEndedSettings(examId);
  const save = useSaveOpenEndedSettings(examId);
  const wizard = useExamWizard(examId);
  const { courseId = '' } = useParams();
  const { isLocked } = useTermLock(courseId);
  const [questionCount, setQuestionCount] = useState('10');
  const [maximumScore, setMaximumScore] = useState('100');
  const [points, setPoints] = useState<string[]>(() => distributeEqually(100, 10).map(String));
  const [equal, setEqual] = useState(true);
  const loaded = settings.data;

  useEffect(() => {
    if (!loaded) return;
    setQuestionCount(String(loaded.questionCount));
    setMaximumScore(String(loaded.maximumScore));
    setPoints(loaded.questionPoints?.map(String) ?? Array.from({ length: loaded.questionCount }, () => ''));
    setEqual(false);
  }, [loaded]);

  if (settings.isLoading) return <LoadingState label="Sınav ayarları yükleniyor..." />;
  const notSavedYet = settings.error instanceof ApiError && settings.error.status === 404;
  if (settings.isError && !notSavedYet) {
    return (
      <Card className="p-6">
        <p className="text-sm text-red-700">{settings.error instanceof Error ? settings.error.message : 'Sınav ayarları alınamadı.'}</p>
        <Button className="mt-4" onClick={() => void settings.refetch()}>Tekrar Dene</Button>
      </Card>
    );
  }

  const count = Number(questionCount);
  const maximum = parseScore(maximumScore) ?? 0;
  const countValid = Number.isInteger(count) && count > 0 && count <= maximumQuestionCount;
  const maximumValid = Number.isFinite(maximum) && maximum > 0;
  const legacy = Boolean(loaded && !loaded.questionPoints?.length);
  const withoutPoints = legacy && points.every(value => value.trim() === '');
  const pointsError = withoutPoints ? null : describePointsError(points, maximum);
  const resetCount = readScoreResetCount(save.error);
  const completed = wizard.isCompleted;
  const readOnly = completed || isLocked;

  const resize = (nextCount: string, nextMaximum: string) => {
    const size = Number(nextCount);
    if (!Number.isInteger(size) || size <= 0 || size > maximumQuestionCount) return;
    if (equal) {
      setPoints(distributeEqually(parseScore(nextMaximum) ?? 0, size).map(String));
      return;
    }
    setPoints(current => Array.from({ length: size }, (_, index) => current[index] ?? ''));
  };

  const buildInput = (confirmScoreReset: boolean): SaveOpenEndedSettingsInput => ({
    questionCount: count,
    maximumScore: maximum,
    ...(equal ? { distributeEqually: true } : {}),
    ...(!equal && !withoutPoints ? { questionPoints: points.map(value => parseScore(value) ?? 0) } : {}),
    ...(confirmScoreReset ? { confirmScoreReset: true } : {}),
  });

  const submit = (confirmScoreReset: boolean) => save.mutate(buildInput(confirmScoreReset), { onSuccess: onNext });

  return (
    <div className="grid min-w-0 grid-cols-1 gap-7">
      <StepIndicator steps={openEndedSteps} currentStep={2} />
      <Card className="p-5 sm:p-8">
        <h1 className="text-xl font-semibold text-ink">Açık Uçlu - Sınav Ayarları</h1>
        {completed && <p role="status" className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Sınav tamamlandığı için ayarlar değiştirilemez.</p>}
        <h2 className="mt-6 text-lg font-semibold text-ink">Soru Sayısı ve Maksimum Puan</h2>
        <div className="mt-4 grid gap-4 sm:grid-cols-2">
          <label className="grid gap-2 text-sm font-semibold">
            Soru Sayısı
            <input type="number" min="1" max={maximumQuestionCount} disabled={readOnly} value={questionCount} onChange={event => { setQuestionCount(event.target.value); resize(event.target.value, maximumScore); }} className="min-h-10 rounded-lg border border-slate-200 px-3" />
          </label>
          <label className="grid gap-2 text-sm font-semibold">
            Maksimum Puan
            <input type="number" min="0.01" step="0.01" disabled={readOnly} value={maximumScore} onChange={event => { setMaximumScore(event.target.value); resize(questionCount, event.target.value); }} className="min-h-10 rounded-lg border border-slate-200 px-3" />
          </label>
        </div>
        <QuestionPointsEditor
          title="Soru Azami Puanları"
          points={points}
          total={sumPoints(points)}
          target={maximumValid ? maximum : null}
          disabled={readOnly}
          onChange={(index, value) => { setEqual(false); setPoints(current => current.map((item, itemIndex) => (itemIndex === index ? value : item))); }}
          onDistribute={() => { setEqual(true); setPoints(distributeEqually(maximum, count).map(String)); }}
        />
        {legacy && !readOnly && <p className="mt-3 text-sm text-slate-500">Bu sınavda soru puanı tanımlı değil; boş bırakırsanız toplam not girişi kullanılmaya devam eder.</p>}
        {pointsError && !readOnly && <p role="alert" className="mt-4 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">{pointsError}</p>}
        {save.isError && resetCount === null && <p className="mt-4 rounded-lg bg-red-50 p-3 text-sm text-red-700">{save.error instanceof Error ? save.error.message : 'Ayarlar kaydedilemedi.'}</p>}
        <div className="mt-6 flex flex-wrap justify-between gap-3">
          <Button variant="secondary" onClick={onBack}>Geri</Button>
          {readOnly
            ? <Button onClick={onNext}>İleri</Button>
            : <Button onClick={() => submit(false)} disabled={save.isPending || !countValid || !maximumValid || pointsError !== null}><Save size={16} />Kaydet ve İleri</Button>}
        </div>
      </Card>
      <ConfirmDialog
        open={resetCount !== null}
        title="Girilen puanlar silinecek"
        message={`${resetCount} öğrencinin girilmiş puanı silinecek. Soru ayarları değiştirilsin mi?`}
        confirmLabel="Puanları Sil ve Kaydet"
        pending={save.isPending}
        onConfirm={() => submit(true)}
        onClose={() => save.reset()}
      />
    </div>
  );
}

function describePointsError(points: string[], maximum: number): string | null {
  const invalid = points.some(value => {
    const parsed = parseScore(value);
    return parsed === null || !Number.isFinite(parsed) || parsed <= 0;
  });
  if (invalid) return 'Her sorunun azami puanı sıfırdan büyük olmalıdır.';
  const total = sumPoints(points);
  return Math.abs(total - maximum) > 0.0001 ? `Soru puanlarının toplamı (${total}) maksimum puana (${maximum}) eşit olmalıdır.` : null;
}
