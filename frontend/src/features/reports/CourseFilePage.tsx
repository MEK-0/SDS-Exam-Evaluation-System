// Ders değerlendirmesi ve alınan önlem metinlerini, önceki dönem karşılığını ve ders dosyası indirmesini sunar.
import { useState } from 'react';
import type { FormEvent } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { useCourseEvaluation, useSaveCourseEvaluation } from '../../hooks/useReports';
import type { CourseEvaluation, PreviousTermEvaluation } from '../../types/api';
import { formatNumber, formatPercent } from '../analysis/formatNumber';
import { ReportDownloads } from '../analysis/ReportDownloads';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

const MAXIMUM_LENGTH = 4000;

export function CourseFilePage() {
  const { courseId = '' } = useParams();
  const navigate = useNavigate();
  const evaluation = useCourseEvaluation(courseId);

  if (evaluation.isLoading) return <LoadingState label="Ders değerlendirmesi yükleniyor..." />;
  if (!evaluation.data) {
    return <ReportErrorCard message={evaluation.error?.message ?? 'Ders değerlendirmesi alınamadı.'} onRetry={() => evaluation.refetch()} />;
  }
  const data = evaluation.data;

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <ReportHeading title="Ders Değerlendirme Dosyası" subtitle={data.termName} />
      <Card className="p-5">
        <h2 className="text-base font-bold text-ink">MÜDEK Ders Dosyası</h2>
        <p className="mb-4 mt-1 text-sm text-slate-500">
          Ders bilgisi, tamamlanmış sınavlar, öğrenme çıktısı başarıları, örnek kâğıtlar ve kaydedilmiş metinler tek dosyada iner.
        </p>
        <ReportDownloads target="courseFile" id={courseId} anonymousDefault />
      </Card>
      <EvaluationForm key={courseId} courseId={courseId} data={data} />
      <PreviousTermCard previous={data.previous} />
      <div className="flex justify-start"><Button variant="ghost" onClick={() => navigate(`/course/${courseId}`)}>Geri</Button></div>
    </div>
  );
}

function EvaluationForm({ courseId, data }: { courseId: string; data: CourseEvaluation }) {
  const save = useSaveCourseEvaluation(courseId);
  const [evaluation, setEvaluation] = useState(data.evaluation ?? '');
  const [measures, setMeasures] = useState(data.measures ?? '');
  const isDirty = evaluation !== (data.evaluation ?? '') || measures !== (data.measures ?? '');

  const submit = (event: FormEvent) => {
    event.preventDefault();
    save.mutate(
      { evaluation: evaluation.trim() || null, measures: measures.trim() || null },
      {
        onSuccess: saved => {
          setEvaluation(saved.evaluation ?? '');
          setMeasures(saved.measures ?? '');
        },
      },
    );
  };

  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Dönem Değerlendirme Metinleri</h2>
      {data.isLocked && (
        <p role="status" className="mt-3 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
          Dönem kapalı ya da arşivlenmiş: değerlendirme metinleri değiştirilemez.
        </p>
      )}
      {!data.isLocked && !data.canEdit && (
        <p role="status" className="mt-3 rounded-lg border border-slate-200 bg-slate-50 p-3 text-sm text-slate-700">
          Bu dersin metinlerini düzenleme yetkiniz yok.
        </p>
      )}
      <form className="mt-4 grid gap-4" onSubmit={submit}>
        <TextField label="Dönem değerlendirmesi" value={evaluation} disabled={!data.canEdit} onChange={setEvaluation} />
        <TextField label="Alınan önlemler" value={measures} disabled={!data.canEdit} onChange={setMeasures} />
        {save.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{save.error.message}</p>}
        {save.isSuccess && !isDirty && <p role="status" className="text-sm text-emerald-700">Ders değerlendirmesi kaydedildi.</p>}
        {isDirty && <p className="text-sm text-amber-700">Kaydedilmemiş değişiklikler indirilen dosyaya girmez.</p>}
        {data.canEdit && (
          <div>
            <Button type="submit" disabled={!isDirty || save.isPending}>{save.isPending ? 'Kaydediliyor...' : 'Kaydet'}</Button>
          </div>
        )}
      </form>
    </Card>
  );
}

function TextField({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) {
  return (
    <div className="grid gap-1.5">
      <label className="grid gap-1.5 text-sm font-medium text-slate-700">
        {label}
        <textarea
          rows={5}
          maxLength={MAXIMUM_LENGTH}
          value={value}
          disabled={disabled}
          onChange={event => onChange(event.target.value)}
          className="rounded-md border border-slate-300 bg-white p-3 font-normal outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100 disabled:bg-slate-50"
        />
      </label>
      <p className="text-right text-xs text-slate-400">{value.length} / {MAXIMUM_LENGTH}</p>
    </div>
  );
}

function PreviousTermCard({ previous }: { previous: PreviousTermEvaluation | null }) {
  if (!previous) {
    return (
      <Card className="p-5">
        <h2 className="text-base font-bold text-ink">Önceki Dönem</h2>
        <p className="mt-2 text-sm text-slate-500">Bu dersin karşılaştırılabilecek önceki dönemi yok.</p>
      </Card>
    );
  }
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">Önceki Dönem: {previous.termName}</h2>
      <h3 className="mt-3 text-sm font-semibold text-slate-700">Alınan önlemler</h3>
      <p className="mt-1 whitespace-pre-wrap break-words text-sm text-slate-600">{previous.measures ?? 'Önlem kaydedilmemiş.'}</p>
      {previous.outcomes.length > 0 && (
        <ReportTable
          label="Önceki dönemle öğrenme çıktısı başarıları"
          columns={['Çıktı', 'Sürüm', 'Tanım', 'Önceki dönem', 'Bu dönem']}
          rows={previous.outcomes.map(item => ({
            key: item.outcomeId,
            cells: [
              item.code,
              formatNumber(item.versionNo),
              item.description,
              formatPercent(item.previousSuccessRate),
              formatPercent(item.currentSuccessRate),
            ],
          }))}
        />
      )}
    </Card>
  );
}
