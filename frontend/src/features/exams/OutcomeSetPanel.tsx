// Katalogdaki güncel öğrenme çıktısı sürümünü gösterir ve onayla dersi yeni sürüme geçirir.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useChangeOutcomeSet, useCourseOutcomeSet } from '../../hooks/useCatalog';
import type { ChangeOutcomeSetResult, ExamType } from '../../types/api';

const EXAM_TYPE_LABELS: Record<ExamType, string> = { Midterm: 'Vize', Final: 'Final', MakeUp: 'Bütünleme' };

export function OutcomeSetPanel({ courseId }: { courseId: string }) {
  const outcomeSet = useCourseOutcomeSet(courseId, true);
  const change = useChangeOutcomeSet(courseId);
  const [confirming, setConfirming] = useState(false);

  if (outcomeSet.isFetching && !outcomeSet.data) return <LoadingState label="Katalogdaki sürüm yükleniyor..." />;
  if (outcomeSet.isError || !outcomeSet.data) {
    return (
      <div className="mt-5 grid justify-items-start gap-2 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
        <p role="alert">{outcomeSet.error?.message ?? 'Öğrenme çıktısı sürümü alınamadı.'}</p>
        <Button variant="secondary" onClick={() => void outcomeSet.refetch()}>Tekrar Dene</Button>
      </div>
    );
  }

  const { boundVersion, currentVersion, canChange, blockedReason, draftMappingCount } = outcomeSet.data;
  if (!currentVersion) {
    return <EmptyState title="Katalogda öğrenme çıktısı yok" description="Bu ders için henüz bir öğrenme çıktısı sürümü bulunmuyor." />;
  }
  const upToDate = boundVersion?.id === currentVersion.id;

  const closeConfirm = () => {
    setConfirming(false);
    change.reset();
  };

  const confirm = () => change.mutate(currentVersion.id, { onSuccess: () => setConfirming(false) });

  return (
    <section className="mt-5 grid gap-3 rounded-lg border border-slate-200 p-4 text-sm" aria-label="Katalog öğrenme çıktıları">
      <p className="font-semibold text-ink">
        Katalogdaki güncel sürüm: {currentVersion.versionNo}
        {' · '}
        {boundVersion ? `Dersin bağlı olduğu sürüm: ${boundVersion.versionNo}` : 'Ders henüz bir sürüme bağlı değil'}
      </p>
      <ol className="grid gap-1 text-slate-600">
        {currentVersion.outcomes.map(outcome => (
          <li key={outcome.id} className="break-words"><span className="font-semibold">{outcome.code}</span> {outcome.description}</li>
        ))}
      </ol>
      {upToDate && <p className="text-green-700">Ders güncel sürüme bağlı.</p>}
      {!upToDate && blockedReason && <p className="rounded-lg bg-amber-50 p-3 text-amber-800">{blockedReason}</p>}
      {!upToDate && canChange && (
        <Button className="justify-self-start" onClick={() => setConfirming(true)}>Yeni Sürüme Geç</Button>
      )}
      {change.data && <ChangeSummary result={change.data} />}
      <Modal open={confirming} title="Yeni Sürüme Geçiş" onClose={closeConfirm}>
        <div className="grid gap-4 text-sm text-slate-600">
          <p>Ders, öğrenme çıktılarının {currentVersion.versionNo}. sürümüne bağlanacak.</p>
          <p className="rounded-lg bg-amber-50 p-3 text-amber-800">
            {draftMappingCount > 0
              ? `Taslak sınavlardaki ${draftMappingCount} soru ilişkisi silinecek ve yeniden işaretlenmesi gerekecek.`
              : 'Silinecek kayıtlı soru ilişkisi yok; kaydedilmemiş işaretler sıfırlanır.'}
          </p>
          {change.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-red-700">{change.error.message}</p>}
          <div className="flex justify-end gap-2">
            <Button variant="secondary" onClick={closeConfirm}>Vazgeç</Button>
            <Button onClick={confirm} disabled={change.isPending}>{change.isPending ? 'Güncelleniyor...' : 'Onayla'}</Button>
          </div>
        </div>
      </Modal>
    </section>
  );
}

function ChangeSummary({ result }: { result: ChangeOutcomeSetResult }) {
  const exams = result.affectedExams
    .map(exam => `${EXAM_TYPE_LABELS[exam.examType]}: ${exam.removedMappingCount}`)
    .join(', ');
  return (
    <p role="status" className="rounded-lg border border-green-100 bg-green-50 p-3 text-green-700">
      Sürüm güncellendi. {result.removedMappingCount > 0
        ? `${result.removedMappingCount} soru ilişkisi silindi (${exams}); lütfen yeniden işaretleyin.`
        : 'Silinen soru ilişkisi yok.'}
    </p>
  );
}
