// Açık uçlu sınavda not yükleme adımını soru soru ya da (puansız eski sınavlarda) toplam ham not olarak sunar.
import { FileSpreadsheet } from 'lucide-react';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { useGrades, useImportOpenEndedGrades, useOpenEndedSettings, useSaveOpenEndedGrade } from '../../hooks/useExams';
import { useTermLock } from '../../hooks/useTermLock';
import type { GradeRow } from '../../types/api';
import { FinalizedNotice } from './FinalizedNotice';
import { GradeReasonDialog } from './GradeReasonDialog';
import { QuestionScoreGrid } from './QuestionScoreGrid';
import { parseScore } from './questionScoreState';
import { gradeStatusLabels, openEndedSteps } from './wizardSteps';

interface StepProps {
  examId: string;
  onBack: () => void;
  onNext: () => void;
}

export function OpenEndedGradeStep({ examId, onBack, onNext }: StepProps) {
  const settings = useOpenEndedSettings(examId);

  return (
    <div className="grid min-w-0 grid-cols-1 gap-7">
      <StepIndicator steps={openEndedSteps} currentStep={3} />
      {settings.isLoading && <LoadingState label="Sınav ayarları yükleniyor..." />}
      {settings.isError && (
        <div className="flex flex-wrap items-center gap-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
          <span>Sınav ayarları alınamadı; soru puanı girişi gösterilemiyor.</span>
          <Button variant="secondary" onClick={() => void settings.refetch()}>Tekrar Dene</Button>
        </div>
      )}
      {!settings.isLoading && (settings.data?.questionPoints?.length
        ? <QuestionScoreGrid examId={examId} title="Açık Uçlu - Not Yükleme" />
        : <TotalScoreTable examId={examId} />)}
      <div className="flex flex-wrap justify-between gap-3">
        <Button variant="secondary" onClick={onBack}>Geri</Button>
        <Button onClick={onNext}>Not Düzenlemeye İlerle</Button>
      </div>
    </div>
  );
}

interface PendingGrade {
  studentId: string;
  rawScore: number | null;
  isAbsent: boolean;
}

function TotalScoreTable({ examId }: { examId: string }) {
  const grades = useGrades(examId);
  const save = useSaveOpenEndedGrade(examId);
  const importGrades = useImportOpenEndedGrades(examId);
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [pending, setPending] = useState<PendingGrade | null>(null);
  const { courseId = '' } = useParams();
  const termLock = useTermLock(courseId);

  if (grades.isLoading) return <LoadingState label="Öğrenciler yükleniyor..." />;
  if (grades.isError || !grades.data) {
    return (
      <Card className="p-6">
        <p className="text-sm text-red-700">Not listesi yüklenemedi.</p>
        <Button className="mt-4" onClick={() => void grades.refetch()}>Tekrar Dene</Button>
      </Card>
    );
  }

  const { rows, isFinalized, finalizedAt } = grades.data;
  const correctable = termLock.canCorrect(isFinalized);

  const saveRow = (row: GradeRow, absent: boolean) => {
    if (absent) {
      if (row.status === 'Absent') return;
      save.reset();
      setPending({ studentId: row.importedStudentId, rawScore: null, isAbsent: true });
      return;
    }
    const draft = drafts[row.importedStudentId];
    const rawScore = parseScore(draft ?? (row.rawScore === null ? '' : String(row.rawScore)));
    if (rawScore === null || !Number.isFinite(rawScore)) return;
    const retypedAfterCompletion = isFinalized && draft !== undefined;
    if (row.status === 'Graded' && row.rawScore === rawScore && !retypedAfterCompletion) return;
    save.reset();
    setPending({ studentId: row.importedStudentId, rawScore, isAbsent: false });
  };

  const confirmSave = async (reason: string) => {
    if (!pending) return;
    try {
      await save.mutateAsync({ ...pending, reason });
      setDrafts(current => Object.fromEntries(Object.entries(current).filter(([id]) => id !== pending.studentId)));
      setPending(null);
    } catch {
      return;
    }
  };

  const error = save.error ?? importGrades.error;

  return (
    <Card className="min-w-0 p-5 sm:p-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold text-ink">Açık Uçlu - Not Yükleme</h1>
          <p className="mt-2 text-sm text-slate-500">Ham sınav notlarını öğrenci numarasına göre girin. Boş not, sıfır puan değildir.</p>
        </div>
        <label className="inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-semibold text-slate-700 hover:border-brand-500 has-[:disabled]:cursor-not-allowed has-[:disabled]:opacity-50">
          <FileSpreadsheet size={16} />Klasik XLSX Yükle
          <input
            type="file"
            accept=".xlsx"
            className="hidden"
            disabled={isFinalized || termLock.isLocked}
            onChange={event => {
              const file = event.target.files?.[0];
              if (file) importGrades.mutate(file, { onSuccess: () => setDrafts({}) });
              event.currentTarget.value = '';
            }}
          />
        </label>
      </div>
      {isFinalized && <FinalizedNotice finalizedAt={finalizedAt} description="Toplu not yükleme kapalıdır; notları gerekçeli olarak tek tek düzeltin." />}
      {isFinalized && <p className="mt-3 text-sm text-slate-500">Ham not, sınav tamamlanırken kaydedilen değerdir; sonraki düzeltmeler nihai notta görünür. İlk nota dönmek için aynı değeri yeniden yazıp kaydedin.</p>}
      {rows.length === 0 ? (
        <EmptyState title="Öğrenci bulunamadı" description="Önce sınıf listesini yükleyin." />
      ) : (
        <fieldset disabled={!correctable} className="mt-5 min-w-0 overflow-x-auto rounded-xl border border-slate-200">
          <table className="w-full min-w-[760px] text-left text-sm">
            <thead className="bg-amber-50">
              <tr>
                <th className="p-3">Öğrenci No</th>
                <th className="p-3">Ad Soyad</th>
                <th className="p-3">Ham Not</th>
                <th className="p-3">Nihai Not</th>
                <th className="p-3">Sınava girmedi</th>
                <th className="p-3">İşlem</th>
              </tr>
            </thead>
            <tbody>
              {rows.map(row => (
                <TotalScoreRow
                  key={row.importedStudentId}
                  row={row}
                  finalized={isFinalized}
                  value={drafts[row.importedStudentId] ?? (row.rawScore === null ? '' : String(row.rawScore))}
                  onChange={value => setDrafts(current => ({ ...current, [row.importedStudentId]: value }))}
                  onSave={saveRow}
                />
              ))}
            </tbody>
          </table>
        </fieldset>
      )}
      {error && <p className="mt-4 rounded-lg bg-red-50 p-3 text-sm text-red-700">{error instanceof Error ? error.message : 'Not kaydedilemedi.'}</p>}
      {importGrades.data && (
        <p className="mt-4 rounded-lg bg-amber-50 p-3 text-sm text-amber-800">
          {importGrades.data.importedCount} not işlendi.{importGrades.data.issues.length > 0 ? ` ${importGrades.data.issues.join(' ')}` : ''}
        </p>
      )}
      {pending && (
        <GradeReasonDialog
          open
          finalized={isFinalized}
          changeCount={1}
          pending={save.isPending}
          serverError={save.error instanceof Error ? save.error.message : null}
          onConfirm={reason => void confirmSave(reason)}
          onClose={() => setPending(null)}
        />
      )}
    </Card>
  );
}

interface TotalScoreRowProps {
  row: GradeRow;
  finalized: boolean;
  value: string;
  onChange: (value: string) => void;
  onSave: (row: GradeRow, absent: boolean) => void;
}

function TotalScoreRow({ row, finalized, value, onChange, onSave }: TotalScoreRowProps) {
  const [absent, setAbsent] = useState(row.status === 'Absent');
  return (
    <tr className="border-t border-slate-100">
      <td className="p-3">{row.studentNumber}</td>
      <td className="p-3 font-medium">
        {row.studentName}
        {row.status === 'Incomplete' && <span className="ml-2 text-xs text-amber-700">{gradeStatusLabels.Incomplete}</span>}
      </td>
      <td className="p-3">
        <input aria-label={`${row.studentNumber} ham not`} disabled={absent} value={absent ? '' : value} onChange={event => onChange(event.target.value)} className="w-28 rounded-lg border border-slate-200 px-3 py-2" />
      </td>
      <td className="p-3 text-slate-600">{row.adjustedScore ?? '-'}</td>
      <td className="p-3">
        <input type="checkbox" aria-label={`${row.studentNumber} sınava girmedi`} disabled={finalized && row.status !== 'Absent'} checked={absent} onChange={event => setAbsent(event.target.checked)} />
      </td>
      <td className="p-3">
        <button type="button" className="text-sm font-semibold text-brand-700 disabled:cursor-not-allowed disabled:text-slate-400" onClick={() => onSave(row, absent)}>Kaydet</button>
      </td>
    </tr>
  );
}
