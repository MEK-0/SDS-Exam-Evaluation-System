// Rapora basılacak sınav tarihini ve sınavın değerlendirmesi metnini düzenler.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Input } from '../../components/ui/Input';
import { LoadingState } from '../../components/ui/State';
import { useExamReportInfo, useSaveExamReportInfo } from '../../hooks/useExams';
import type { ExamReportInfo } from '../../types/api';

const MAXIMUM_NOTE_LENGTH = 2000;

export function ReportInfoCard({ examId }: { examId: string }) {
  const info = useExamReportInfo(examId);

  return (
    <Card className="p-5 print:hidden">
      <h2 className="text-base font-bold text-ink">Rapor Bilgileri</h2>
      <p className="mt-1 text-sm text-slate-500">İndirilen sınav raporuna basılır. İki alan da isteğe bağlıdır.</p>
      {info.isLoading && <LoadingState label="Rapor bilgileri yükleniyor..." />}
      {info.isError && (
        <div className="mt-4">
          <p role="alert" className="text-sm text-red-700">{info.error.message}</p>
          <Button variant="secondary" className="mt-3" onClick={() => info.refetch()}>Tekrar Dene</Button>
        </div>
      )}
      {info.data && <ReportInfoForm key={examId} examId={examId} info={info.data} />}
    </Card>
  );
}

function ReportInfoForm({ examId, info }: { examId: string; info: ExamReportInfo }) {
  const save = useSaveExamReportInfo(examId);
  const [examDate, setExamDate] = useState(info.examDate ?? '');
  const [note, setNote] = useState(info.evaluationNote ?? '');
  const submit = () => save.mutate({ examDate: examDate || null, evaluationNote: note.trim() || null });
  const locked = info.isLocked === true;

  return (
    <div className="mt-4 grid gap-4">
      {locked && <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Dönem kapalı, değiştirilemez</p>}
      <div className="max-w-xs">
        <Input label="Sınav tarihi" type="date" disabled={locked} value={examDate} onChange={event => { save.reset(); setExamDate(event.target.value); }} />
      </div>
      <label className="grid gap-1.5 text-sm font-medium text-slate-700">
        Sınavın Değerlendirmesi
        <textarea
          value={note}
          disabled={locked}
          maxLength={MAXIMUM_NOTE_LENGTH}
          onChange={event => { save.reset(); setNote(event.target.value); }}
          className="min-h-28 resize-y rounded-md border border-slate-300 bg-white px-3 py-2 font-normal outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100 disabled:bg-slate-50 disabled:text-slate-500"
        />
      </label>
      <p className="text-xs text-slate-500">{note.length} / {MAXIMUM_NOTE_LENGTH} karakter</p>
      <div className="flex flex-wrap items-center gap-3">
        <Button onClick={submit} disabled={locked || save.isPending}>{save.isPending ? 'Kaydediliyor...' : 'Rapor Bilgilerini Kaydet'}</Button>
        {save.isSuccess && <span role="status" className="text-sm text-green-600">Rapor bilgileri kaydedildi.</span>}
      </div>
      {save.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{save.error.message}</p>}
    </div>
  );
}
