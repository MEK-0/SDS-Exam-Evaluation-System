// Açık uçlu ve karma sınavda soru soru puan ızgarasını, Excel şablonunu, toplu yüklemeyi ve uyarıları sunar.
import { Download, FileSpreadsheet, Save } from 'lucide-react';
import { useState } from 'react';
import { useParams } from 'react-router-dom';
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useDownloadQuestionScoreTemplate, useImportOpenEndedGrades, useQuestionScores, useSaveOpenEndedGrade, useSaveQuestionScores } from '../../hooks/useExams';
import { useTermLock } from '../../hooks/useTermLock';
import { readOverrideReplacementCount, readScoreRemovalCount } from '../../services/apiError';
import type { QuestionScoreSheet, StudentQuestionScoresInput, StudentScoreRow } from '../../types/api';
import { downloadBlob } from './downloadBlob';
import { FinalizedNotice } from './FinalizedNotice';
import { GradeReasonDialog } from './GradeReasonDialog';
import { changedScores, isInvalidScore, parseScore, storedScore, type ScoreDrafts } from './questionScoreState';
import { gradeStatusLabels } from './wizardSteps';

type PendingAction =
  | { kind: 'scores'; students: StudentQuestionScoresInput[] }
  | { kind: 'absent'; studentId: string };

interface Confirmation {
  title: string;
  message: string;
  confirmLabel: string;
  reason: string;
}

interface QuestionScoreGridProps {
  examId: string;
  title: string;
  mixed?: boolean;
  onBackToMatching?: () => void;
}

export function QuestionScoreGrid({ examId, title, mixed = false, onBackToMatching }: QuestionScoreGridProps) {
  const sheetQuery = useQuestionScores(examId);
  const saveMutation = useSaveQuestionScores(examId);
  const absentMutation = useSaveOpenEndedGrade(examId);
  const importMutation = useImportOpenEndedGrades(examId);
  const templateMutation = useDownloadQuestionScoreTemplate(examId);
  const [drafts, setDrafts] = useState<ScoreDrafts>({});
  const [pending, setPending] = useState<PendingAction | null>(null);
  const [query, setQuery] = useState('');
  const [confirmation, setConfirmation] = useState<Confirmation | null>(null);
  const { courseId = '' } = useParams();
  const termLock = useTermLock(courseId);

  if (sheetQuery.isLoading) return <LoadingState label="Soru puanları yükleniyor..." />;
  if (sheetQuery.isError || !sheetQuery.data) {
    return (
      <Card className="p-6">
        <p className="text-sm text-red-700">{sheetQuery.error instanceof Error ? sheetQuery.error.message : 'Soru puanları yüklenemedi.'}</p>
        <Button className="mt-4" onClick={() => void sheetQuery.refetch()}>Tekrar Dene</Button>
      </Card>
    );
  }

  const sheet = sheetQuery.data;
  const correctable = termLock.canCorrect(sheet.isFinalized);
  const changes = sheet.students
    .map(row => ({ importedStudentId: row.importedStudentId, scores: changedScores(row, drafts) }))
    .filter(item => item.scores.length > 0);
  const invalidCount = countInvalid(sheet, drafts);
  const hasIncompleteCorrection = sheet.isFinalized && changes.some(change => {
    const row = sheet.students.find(item => item.importedStudentId === change.importedStudentId);
    return row !== undefined && sheet.questions.some(question => {
      const draft = drafts[row.importedStudentId]?.[question.questionNumber];
      return (draft === undefined ? storedScore(row, question.questionNumber) : parseScore(draft)) === null;
    });
  });
  const conflicts = sheet.students.filter(row => row.hasConflict);
  const missingCount = sheet.students.filter(row => {
    if (row.isEntryComplete) return false;
    return mixed ? row.hasOpticalRecord === true : row.status !== 'Absent';
  }).length;
  const visibleRows = sheet.students.filter(row => `${row.studentNumber} ${row.studentName}`.toLocaleLowerCase('tr-TR').includes(query.toLocaleLowerCase('tr-TR')));
  const actionError = pending?.kind === 'absent' ? absentMutation.error : saveMutation.error;

  const openAction = (action: PendingAction) => {
    saveMutation.reset();
    absentMutation.reset();
    setConfirmation(null);
    setPending(action);
  };

  const clearScores = (rows: StudentScoreRow[]) => openAction({
    kind: 'scores',
    students: rows.map(row => ({
      importedStudentId: row.importedStudentId,
      scores: row.scores.filter(item => item.points !== null).map(item => ({ questionNumber: item.questionNumber, points: null })),
    })),
  });

  const forgetDrafts = (studentIds: string[]) => setDrafts(current => Object.fromEntries(Object.entries(current).filter(([id]) => !studentIds.includes(id))));

  const closeAction = () => {
    setPending(null);
    setConfirmation(null);
  };

  const confirm = async (reason: string, approved = false) => {
    if (!pending) return;
    try {
      if (pending.kind === 'absent') {
        await absentMutation.mutateAsync({ studentId: pending.studentId, rawScore: null, isAbsent: true, reason, ...(approved && { confirmScoreRemoval: true }) });
        forgetDrafts([pending.studentId]);
      } else {
        await saveMutation.mutateAsync({ students: pending.students, reason, ...(approved && { confirmOverrideReplacement: true }) });
        forgetDrafts(pending.students.map(item => item.importedStudentId));
      }
      closeAction();
    } catch (error) {
      setConfirmation(describeConfirmation(error, reason));
    }
  };

  const downloadTemplate = () => templateMutation.mutate(undefined, { onSuccess: blob => downloadBlob(blob, 'soru-puanlari.xlsx') });

  return (
    <Card className="min-w-0 p-5 sm:p-8">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-xl font-semibold text-ink">{title}</h1>
          <p className="mt-2 text-sm text-slate-500">Puanları soru soru girin. Boş hücre sıfır puan değildir.</p>
        </div>
        <div className="flex flex-wrap gap-3">
          <Button variant="secondary" onClick={downloadTemplate} disabled={templateMutation.isPending}><Download size={16} />Excel Şablonu İndir</Button>
          <label className="inline-flex min-h-10 cursor-pointer items-center gap-2 rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-semibold text-slate-700 hover:border-brand-500 has-[:disabled]:cursor-not-allowed has-[:disabled]:opacity-50">
            <FileSpreadsheet size={16} />Excel'den Yükle
            <input
              type="file"
              accept=".xlsx"
              className="hidden"
              disabled={sheet.isFinalized || termLock.isLocked || importMutation.isPending}
              onChange={event => {
                const file = event.target.files?.[0];
                if (file) importMutation.mutate(file, { onSuccess: () => setDrafts({}) });
                event.currentTarget.value = '';
              }}
            />
          </label>
        </div>
      </div>

      {sheet.isFinalized && <FinalizedNotice finalizedAt={null} description="Toplu yükleme kapalıdır; soru puanlarını gerekçeli olarak düzeltin. Düzeltilen öğrencinin tüm soruları dolu olmalıdır." />}

      {conflicts.length > 0 && (
        <div role="alert" className="mt-4 rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800">
          <p className="font-semibold">{sheet.conflictCount} öğrenci optikte kayıtlı değil ama açık uçlu puanı var.</p>
          <p className="mt-1">Sınav bu durum çözülmeden tamamlanamaz. Veri eşleştirmesini düzeltin ya da bu öğrencilerin açık uçlu puanlarını silin.</p>
          <ul className="mt-2 list-disc pl-5">
            {conflicts.map(row => <li key={row.importedStudentId}>{row.studentNumber} - {row.studentName}</li>)}
          </ul>
          <div className="mt-3 flex flex-wrap gap-3">
            {onBackToMatching && <Button variant="secondary" onClick={onBackToMatching}>Eşleştirmeye Dön</Button>}
            <Button variant="secondary" disabled={!correctable} onClick={() => clearScores(conflicts)}>Bu Öğrencilerin Puanlarını Sil</Button>
          </div>
        </div>
      )}
      {missingCount > 0 && <p role="status" className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">{missingCount} öğrencinin puan girişi eksik. Eksik giriş varken sınav tamamlanamaz.</p>}

      {sheet.students.length === 0 ? (
        <EmptyState title="Öğrenci bulunamadı" description="Önce sınıf listesini yükleyin." />
      ) : (
        <>
          <input value={query} onChange={event => setQuery(event.target.value)} placeholder="Öğrenci ara (numara veya isim)..." className="mt-5 min-h-10 w-full rounded-lg border border-slate-200 bg-slate-50 px-3 text-sm outline-none focus:border-brand-500" />
          <div className="mt-3 max-h-[520px] overflow-auto rounded-xl border border-slate-200">
            <table className="w-full min-w-max text-left text-sm">
              <thead className="sticky top-0 z-20 bg-amber-50 text-xs text-slate-700">
                <tr>
                  <th className="sticky left-0 z-10 bg-amber-50 p-3">Öğrenci</th>
                  {sheet.questions.map(question => (
                    <th key={question.questionNumber} className="p-3 text-center">
                      S{question.questionNumber}
                      <span className="block font-normal text-slate-500">/ {question.maximumPoints}</span>
                    </th>
                  ))}
                  <th className="p-3 text-center">Açık Uçlu Toplam</th>
                  {mixed && <th className="p-3 text-center">Optik Puan</th>}
                  <th className="p-3">Durum</th>
                </tr>
              </thead>
              <tbody>
                {visibleRows.map(row => (
                  <tr key={row.importedStudentId} className="border-t border-slate-100">
                    <td className="sticky left-0 z-10 max-w-44 bg-white p-3 sm:max-w-64">
                      <span className="block font-medium text-ink">{row.studentName}</span>
                      <span className="text-xs text-slate-500">{row.studentNumber}</span>
                    </td>
                    {sheet.questions.map(question => {
                      const stored = storedScore(row, question.questionNumber);
                      const value = drafts[row.importedStudentId]?.[question.questionNumber] ?? (stored === null ? '' : String(stored));
                      const invalid = isInvalidScore(value, question);
                      return (
                        <td key={question.questionNumber} className="p-2 text-center">
                          <input
                            type="text"
                            inputMode="decimal"
                            aria-label={`${row.studentNumber} S${question.questionNumber} puanı`}
                            aria-invalid={invalid}
                            disabled={!correctable || (sheet.isFinalized && row.status !== 'Graded' && row.status !== 'Absent')}
                            value={value}
                            onChange={event => {
                              const text = event.target.value;
                              setDrafts(current => ({
                                ...current,
                                [row.importedStudentId]: { ...current[row.importedStudentId], [question.questionNumber]: text },
                              }));
                            }}
                            className={`h-9 w-16 rounded-lg border px-2 text-center text-sm outline-none focus:border-brand-500 disabled:bg-slate-50 ${invalid ? 'border-red-400 bg-red-50' : 'border-slate-200'}`}
                          />
                        </td>
                      );
                    })}
                    <td className="p-3 text-center font-semibold">{row.scores.some(item => item.points !== null) ? row.enteredTotal : '-'}</td>
                    {mixed && <td className="p-3 text-center">{row.opticalScore ?? '-'}</td>}
                    <td className="p-3">
                      <div className="flex flex-wrap items-center gap-2">
                        <RowStatus row={row} mixed={mixed} />
                        {!mixed && !sheet.isFinalized && row.status !== 'Absent' && (
                          <button type="button" disabled={!correctable} className="text-xs text-slate-500 underline disabled:cursor-not-allowed disabled:opacity-50" onClick={() => openAction({ kind: 'absent', studentId: row.importedStudentId })}>Girmedi işaretle</button>
                        )}
                        {row.hasConflict && (
                          <button type="button" disabled={!correctable} className="text-xs text-red-700 underline disabled:cursor-not-allowed disabled:opacity-50" onClick={() => clearScores([row])}>Puanları sil</button>
                        )}
                      </div>
                      {mixed && sheet.isFinalized && row.status === 'Absent' && <RestoreNote canRestore={row.canRestoreOpticalScore === true} />}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          {invalidCount > 0 && <p role="alert" className="mt-3 text-sm text-red-700">{invalidCount} hücrede geçersiz puan var. Puan 0 ile sorunun azami puanı arasında olmalıdır.</p>}
          {hasIncompleteCorrection && <p role="alert" className="mt-3 text-sm text-red-700">Tamamlanmış sınavda düzeltilen öğrencinin tüm soru puanları dolu olmalıdır.</p>}
          <div className="mt-4 flex justify-end">
            <Button onClick={() => openAction({ kind: 'scores', students: changes })} disabled={!correctable || changes.length === 0 || invalidCount > 0 || hasIncompleteCorrection}>
              <Save size={16} />Puanları Kaydet{changes.length > 0 ? ` (${changes.length} öğrenci)` : ''}
            </Button>
          </div>
        </>
      )}

      {templateMutation.isError && <p className="mt-4 rounded-lg bg-red-50 p-3 text-sm text-red-700">Excel şablonu indirilemedi.</p>}
      {importMutation.isError && <p className="mt-4 rounded-lg bg-red-50 p-3 text-sm text-red-700">{importMutation.error instanceof Error ? importMutation.error.message : 'Soru puanları yüklenemedi.'}</p>}
      {importMutation.data && (
        <div role="status" className="mt-4 rounded-lg bg-amber-50 p-3 text-sm text-amber-800">
          <p>{importMutation.data.importedCount} öğrencinin puanı işlendi.</p>
          {importMutation.data.issues.length > 0 && (
            <ul className="mt-2 max-h-40 list-disc overflow-y-auto pl-5">
              {importMutation.data.issues.map((issue, index) => <li key={`${index}-${issue}`}>{issue}</li>)}
            </ul>
          )}
        </div>
      )}

      {confirmation && (
        <ConfirmDialog
          open
          title={confirmation.title}
          message={confirmation.message}
          confirmLabel={confirmation.confirmLabel}
          pending={saveMutation.isPending || absentMutation.isPending}
          onConfirm={() => void confirm(confirmation.reason, true)}
          onClose={closeAction}
        />
      )}
      {pending && !confirmation && (
        <GradeReasonDialog
          open
          finalized={sheet.isFinalized}
          changeCount={pending.kind === 'absent' ? 1 : pending.students.length}
          pending={saveMutation.isPending || absentMutation.isPending}
          serverError={actionError instanceof Error ? actionError.message : null}
          onConfirm={reason => void confirm(reason)}
          onClose={closeAction}
        />
      )}
    </Card>
  );
}

function describeConfirmation(error: unknown, reason: string): Confirmation | null {
  const removalCount = readScoreRemovalCount(error);
  if (removalCount !== null) {
    return {
      title: 'Soru puanları silinecek',
      message: `${removalCount} soru puanı silinecek. Devam edilsin mi?`,
      confirmLabel: 'Puanları Sil ve Kaydet',
      reason,
    };
  }
  const overriddenCount = readOverrideReplacementCount(error);
  if (overriddenCount === null) return null;
  return {
    title: 'Elle verilmiş nihai not değişecek',
    message: `${overriddenCount} öğrencinin elle verilmiş nihai notu, soru puanlarından hesaplanan notla değiştirilecek. Devam edilsin mi?`,
    confirmLabel: 'Notu Değiştir ve Kaydet',
    reason,
  };
}

function countInvalid(sheet: QuestionScoreSheet, drafts: ScoreDrafts): number {
  return Object.values(drafts).reduce((total, cells) => total + sheet.questions.filter(question => isInvalidScore(cells[question.questionNumber] ?? '', question)).length, 0);
}

function RestoreNote({ canRestore }: { canRestore: boolean }) {
  return (
    <p className="mt-2 max-w-56 text-xs text-slate-500">
      {canRestore ? 'Notlandırılırsa optik puanı geri yüklenir.' : 'Optik kaydı yok; notlandırılırsa optik puanı 0 kalır.'}
    </p>
  );
}

function RowStatus({ row, mixed }: { row: StudentScoreRow; mixed: boolean }) {
  const hasEntry = row.scores.some(item => item.points !== null);
  if (mixed && row.hasOpticalRecord === false && row.status !== 'Graded') return <Badge tone="warning">Optikte kayıt yok</Badge>;
  if (row.status !== 'Absent' && hasEntry && !row.isEntryComplete) return <Badge tone="warning">{gradeStatusLabels.Incomplete}</Badge>;
  if (mixed && row.isEntryComplete && row.status !== 'Graded') return <Badge>Puanlar girildi</Badge>;
  return <Badge tone={row.status === 'Graded' ? 'success' : 'neutral'}>{gradeStatusLabels[row.status]}</Badge>;
}
