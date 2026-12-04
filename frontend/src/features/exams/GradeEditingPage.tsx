/* Not Düzenleme adımında puanları, düzeltmeleri ve proje notlarını yönetir. */
import { Download, FileSpreadsheet, Search } from 'lucide-react';
import { useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Modal } from '../../components/ui/Modal';
import { LoadingState } from '../../components/ui/State';
import { ReasonField, validateReason } from '../../components/ui/ReasonField';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { useAddBonus, useCalculateGrades, useGrades, useImportProjectGrades, useOpenEndedSettings, useSaveOpenEndedGrade, useUpdateGrade } from '../../hooks/useExams';
import type { GradeRow } from '../../types/api';
import { FinalizedCorrectionWarning, FinalizedNotice } from './FinalizedNotice';
import { GradeReasonDialog } from './GradeReasonDialog';
import { useExamWizard } from './useExamWizard';
import { gradeStatusLabels } from './wizardSteps';

interface ScoreChange { studentId: string; value: number; }

export function GradeEditingPage() {
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { courseId = '', examType = '' } = useParams();
  const examId = searchParams.get('examId') ?? '';
  const wizard = useExamWizard(examId);
  const openEnded = searchParams.get('mode') === 'open-ended' || wizard.isOpenEnded;
  const wizardSteps = wizard.steps;
  const currentStep = wizard.isMixed ? 5 : 4;
  const settingsQuery = useOpenEndedSettings(openEnded ? examId : '');
  const questionScored = Boolean(settingsQuery.data?.questionPoints?.length);
  const gradesQuery = useGrades(examId);
  const calculateMutation = useCalculateGrades(examId);
  const updateMutation = useUpdateGrade(examId);
  const openEndedGradeMutation = useSaveOpenEndedGrade(examId);
  const bonusMutation = useAddBonus(examId);
  const projectMutation = useImportProjectGrades(examId);
  const calculationStarted = useRef(false);
  const editedIds = useRef(new Set<string>());
  const [query, setQuery] = useState('');
  const [selectedIds, setSelectedIds] = useState<string[]>([]);
  const [draftScores, setDraftScores] = useState<Record<string, string>>({});
  const [bonusOpen, setBonusOpen] = useState(false);
  const [bonusReason, setBonusReason] = useState('');
  const [bonusReasonError, setBonusReasonError] = useState<string | null>(null);
  const [pendingChanges, setPendingChanges] = useState<ScoreChange[] | null>(null);
  const [bonusAmount, setBonusAmount] = useState('');
  const [projectOpen, setProjectOpen] = useState(false);
  const [projectFile, setProjectFile] = useState<File | null>(null);

  const grades = gradesQuery.data;
  useEffect(() => {
    if (openEnded || wizard.isLoading || !grades || grades.isFinalized || calculationStarted.current || calculateMutation.isPending) return;
    calculationStarted.current = true;
    calculateMutation.mutate();
  }, [calculateMutation, grades, openEnded, wizard.isLoading]);
  useEffect(() => {
    if (!grades) return;
    editedIds.current.clear();
    setDraftScores(storedDrafts(grades.rows, openEnded));
  }, [grades, openEnded]);

  const filteredRows = useMemo(() => grades?.rows.filter(row => `${row.studentNumber} ${row.studentName}`.toLocaleLowerCase('tr-TR').includes(query.toLocaleLowerCase('tr-TR'))) ?? [], [grades, query]);
  const allSelectableSelected = filteredRows.filter(row => row.status === 'Graded').length > 0 && filteredRows.filter(row => row.status === 'Graded').every(row => selectedIds.includes(row.importedStudentId));
  const error = gradesQuery.error ?? calculateMutation.error ?? updateMutation.error ?? openEndedGradeMutation.error ?? bonusMutation.error ?? projectMutation.error;

  if (gradesQuery.isLoading || calculateMutation.isPending) return <><StepIndicator steps={wizardSteps} currentStep={currentStep} /><LoadingState label={calculateMutation.isPending ? 'Notlar hesaplanıyor...' : 'Notlar yükleniyor...'} /></>;
  if (gradesQuery.isError || !grades) return <Card className="p-6"><p className="text-sm text-red-700">Notlar alınamadı: {error instanceof Error ? error.message : 'Sınav verileri bulunamadı.'}</p></Card>;

  const collectChange = (row: GradeRow): ScoreChange | null => {
    const draft = (draftScores[row.importedStudentId] ?? '').trim();
    if (draft === '') return null;
    const value = Number(draft.replace(',', '.'));
    if (!Number.isFinite(value) || value < 0) return null;
    if (!openEnded && value > 100) return null;
    const stored = openEnded ? row.rawScore : row.adjustedScore;
    const retypedAfterCompletion = openEnded && grades.isFinalized && editedIds.current.has(row.importedStudentId);
    return stored !== value || retypedAfterCompletion ? { studentId: row.importedStudentId, value } : null;
  };
  const requestSave = (targetRows: GradeRow[]) => {
    const changes = targetRows.map(collectChange).filter((change): change is ScoreChange => change !== null);
    if (changes.length === 0) return;
    updateMutation.reset();
    openEndedGradeMutation.reset();
    setPendingChanges(changes);
  };
  const confirmChanges = async (reason: string) => {
    if (!pendingChanges) return;
    try {
      for (const change of pendingChanges) {
        if (openEnded) await openEndedGradeMutation.mutateAsync({ studentId: change.studentId, rawScore: change.value, isAbsent: false, reason });
        else await updateMutation.mutateAsync({ studentId: change.studentId, adjustedScore: change.value, reason });
      }
      setPendingChanges(null);
    } catch {
      return;
    }
  };
  const dialogError = updateMutation.error ?? openEndedGradeMutation.error;
  const toggleStudent = (id: string) => setSelectedIds(current => current.includes(id) ? current.filter(item => item !== id) : [...current, id]);
  const toggleAll = () => { const selectable = filteredRows.filter(row => row.status === 'Graded').map(row => row.importedStudentId); setSelectedIds(allSelectableSelected ? [] : selectable); };
  const addBonus = () => {
    const amount = Number(bonusAmount.replace(',', '.'));
    if (!Number.isFinite(amount) || amount <= 0 || selectedIds.length === 0) return;
    const reasonError = validateReason(bonusReason);
    setBonusReasonError(reasonError);
    if (reasonError) return;
    bonusMutation.mutate({ importedStudentIds: selectedIds, amount, idempotencyKey: crypto.randomUUID(), reason: bonusReason.trim() }, { onSuccess: () => { setBonusOpen(false); setBonusAmount(''); setBonusReason(''); setSelectedIds([]); } });
  };
  const modeQuery = openEnded ? '&mode=open-ended' : '';
  const saveAndContinue = () => navigate(`/course/${courseId}/exam/${examType}/learning-outcomes?examId=${examId}${modeQuery}`);
  const openScoreEntry = () => navigate(openEnded
    ? `/course/${courseId}/exam/${examType}/new?examId=${examId}&mode=open-ended&step=3`
    : `/course/${courseId}/exam/${examType}/open-scores?examId=${examId}`);
  const openMatching = () => navigate(`/course/${courseId}/exam/${examType}/matching?examId=${examId}`);
  const goBack = () => {
    if (openEnded || wizard.isMixed) {
      openScoreEntry();
      return;
    }
    openMatching();
  };
  const conflictIds = grades.manualScoreConflictStudentIds ?? [];
  const conflictRows = grades.rows.filter(row => conflictIds.includes(row.importedStudentId));
  const incompleteCount = grades.rows.filter(row => row.status === 'Incomplete').length;
  const exportCsv = () => { const header = 'Öğrenci No,Ad Soyad,Ham Puan,100\'lük Karşılık,Eklemeler,Nihai Not'; const lines = grades.rows.map(row => [row.studentNumber, row.studentName, row.rawScore ?? missingScore(row), row.scaledScore ?? '-', row.adjustmentAmount || '-', row.adjustedScore ?? missingScore(row)].map(value => `"${String(value).replace(/"/g, '""')}"`).join(',')); const blob = new Blob([`\ufeff${[header, ...lines].join('\n')}`], { type: 'text/csv;charset=utf-8' }); const url = URL.createObjectURL(blob); const anchor = document.createElement('a'); anchor.href = url; anchor.download = 'notlar.csv'; anchor.click(); URL.revokeObjectURL(url); };

  return <div className="grid min-w-0 grid-cols-1 gap-7"><StepIndicator steps={wizardSteps} currentStep={currentStep} /><Card className="p-5 sm:p-8"><div className="flex flex-wrap items-center justify-between gap-4"><h1 className="text-xl font-semibold text-ink">Not Düzenleme</h1><div className="flex flex-wrap gap-3"><Button variant="secondary" onClick={() => setProjectOpen(true)}><FileSpreadsheet size={16} /> Proje Notları Yükle</Button><Button variant="secondary" onClick={() => setBonusOpen(true)} disabled={selectedIds.length === 0}>Bonus Ekle</Button></div></div>{grades.isFinalized && <FinalizedNotice finalizedAt={grades.finalizedAt} description="Notlar yeniden hesaplanamaz; değişiklik yalnız gerekçeli not düzeltmesi veya bonus ile yapılır." />}{grades.isFinalized && openEnded && !questionScored && (
    <p className="mt-3 text-sm text-slate-500">Ham not, sınav tamamlanırken kaydedilen değerdir; sonraki düzeltmeler nihai notta görünür. İlk nota dönmek için aynı değeri yeniden yazıp kaydedin.</p>
  )}{conflictIds.length > 0 && (
    <div role="alert" className="mt-4 rounded-lg border border-red-200 bg-red-50 p-4 text-sm text-red-800">
      <p className="font-semibold">{conflictIds.length} öğrenci optikte kayıtlı değil ama açık uçlu puanı var. Sınav bu durum çözülmeden tamamlanamaz.</p>
      <ul className="mt-2 list-disc pl-5">{conflictRows.map(row => <li key={row.importedStudentId}>{row.studentNumber} - {row.studentName}</li>)}</ul>
      <div className="mt-3 flex flex-wrap gap-3">
        <Button variant="secondary" onClick={openMatching}>Eşleştirmeye Dön</Button>
        <Button variant="secondary" onClick={openScoreEntry}>Açık Uçlu Puanları Sil</Button>
      </div>
    </div>
  )}{incompleteCount > 0 && <p role="status" className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">{incompleteCount} öğrencide eksik giriş var; sınav tamamlanmadan önce puanları tamamlayın.</p>}{(wizard.isMixed || questionScored) && (
    <div className="mt-4 flex flex-wrap items-center gap-3 text-sm text-slate-600">
      <span>{wizard.isMixed ? 'Açık uçlu soru puanları ayrı adımda düzeltilir.' : 'Bu sınavda ham puan soru puanlarından hesaplanır.'}</span>
      <Button variant="secondary" onClick={openScoreEntry}>Soru Puanlarına Git</Button>
    </div>
  )}<div className="mt-6 flex items-center gap-2 rounded-lg border border-slate-200 bg-slate-50 px-3"><Search size={17} className="text-slate-400" /><input value={query} onChange={event => setQuery(event.target.value)} placeholder="Öğrenci ara (numara veya isim)..." className="min-h-11 w-full bg-transparent text-sm outline-none placeholder:text-slate-400" /></div><div className="mt-3 overflow-x-auto rounded-xl border border-slate-200"><div className="max-h-[510px] min-w-[920px] overflow-y-auto"><table className="w-full text-left text-sm"><thead className="sticky top-0 z-10 bg-amber-50 text-xs text-slate-700"><tr><th className="w-14 px-4 py-3"><input type="checkbox" checked={allSelectableSelected} onChange={toggleAll} aria-label="Notlandırılmış öğrencilerin tümünü seç" /></th><th className="px-4 py-3">Öğrenci No ↕</th><th className="px-4 py-3">Ad Soyad ↕</th><th className="px-4 py-3 text-center">Ham Puan ↕</th>{!openEnded && <th className="px-4 py-3 text-center">100'lük Karşılık</th>}<th className="px-4 py-3 text-center">Eklemeler</th><th className="px-4 py-3 text-center">Nihai Not ↕</th><th className="px-4 py-3 text-center">Harf Notu</th></tr></thead><tbody>{filteredRows.map(row => <GradeRowView key={row.importedStudentId} row={row} openEnded={openEnded} rawEditable={openEnded && !questionScored && (row.status !== 'Absent' || grades.isFinalized)} selected={selectedIds.includes(row.importedStudentId)} draftValue={draftScores[row.importedStudentId] ?? ''} onToggle={() => toggleStudent(row.importedStudentId)} onDraftChange={value => {
    editedIds.current.add(row.importedStudentId);
    setDraftScores(current => ({ ...current, [row.importedStudentId]: value }));
  }} onSave={() => requestSave([row])} />)}</tbody></table></div></div>{grades.pendingCancellationSuggestionCount > 0 && <p role="status" className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">{grades.pendingCancellationSuggestionCount} bekleyen soru iptal önerisi var; sınav tamamlanmadan önce karara bağlanmalı.</p>}{error && <p className="mt-4 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{error instanceof Error ? error.message : 'Not işlemi sırasında hata oluştu.'}</p>}<div className="mt-4 text-xs text-slate-500">{projectMutation.data?.issues.length ? projectMutation.data.issues.join(' ') : projectMutation.data ? `${projectMutation.data.importedCount} proje notu işlendi.` : ''}</div></Card><Card className="p-5 sm:p-6"><h2 className="text-lg font-semibold text-ink">Özet İstatistikler</h2><div className="mt-5 grid gap-5 sm:grid-cols-2 lg:grid-cols-6"><Stat label="Toplam / Giren" value={`${grades.summary.totalStudentCount} / ${grades.summary.gradedStudentCount}`} /><Stat label="Ortalama Puan" value={formatScore(grades.summary.averageScore)} /><Stat label="Medyan" value={formatScore(grades.summary.medianScore)} /><Stat label="Std. Sapma" value={formatScore(grades.summary.standardDeviation)} /><Stat label="En Yüksek Puan" value={formatScore(grades.summary.highestScore)} /><Stat label="En Düşük Puan" value={formatScore(grades.summary.lowestScore)} /></div><Button variant="secondary" className="mt-5" onClick={exportCsv}><Download size={16} /> Excel'e Aktar</Button></Card><div className="flex flex-wrap items-center justify-between gap-3"><Button variant="ghost" onClick={goBack}>Geri</Button><div className="flex gap-3"><Button variant="secondary" onClick={() => requestSave(filteredRows)}>Kaydet</Button><Button onClick={saveAndContinue} disabled={grades.rows.length === 0}>İleri</Button></div></div><Modal open={bonusOpen} title="Bonus Ekle" onClose={() => setBonusOpen(false)}><p className="text-sm text-slate-500">{selectedIds.length} öğrenciye uygulanacak bonus puanını girin.</p>{grades.isFinalized && <FinalizedCorrectionWarning />}<input type="number" min="0.01" max="100" step="0.01" value={bonusAmount} onChange={event => setBonusAmount(event.target.value)} placeholder="Bonus puanı" className="mt-5 min-h-10 w-full rounded-lg border border-slate-200 px-3 text-sm outline-none focus:border-brand-500" /><ReasonField value={bonusReason} onChange={value => { setBonusReason(value); setBonusReasonError(null); }} error={bonusReasonError} /><Button className="mt-5 w-full" onClick={addBonus} disabled={!bonusAmount || bonusMutation.isPending}>Bonusu Uygula</Button></Modal>{pendingChanges && <GradeReasonDialog open finalized={grades.isFinalized} changeCount={pendingChanges.length} pending={updateMutation.isPending || openEndedGradeMutation.isPending} serverError={dialogError instanceof Error ? dialogError.message : null} onConfirm={confirmChanges} onClose={() => setPendingChanges(null)} />}<Modal open={projectOpen} title="Proje / Ek Sınav Notu Yükleme" onClose={() => { setProjectOpen(false); setProjectFile(null); }}><p className="text-sm text-slate-500">Öğrencilerin proje veya ek sınav notlarını Excel dosyası ile toplu olarak güncelleyebilirsiniz.</p><div className="mt-4 rounded-lg bg-amber-50 p-3 text-xs text-amber-800">Beklenen sütunlar: OGRENCINO, ADSOYAD, SINAVNOTU</div><div className="mt-4 overflow-x-auto rounded-lg border border-slate-200"><table className="min-w-full text-xs"><thead className="bg-slate-50"><tr><th className="px-3 py-2 text-left">OGRENCINO</th><th className="px-3 py-2 text-left">ADSOYAD</th><th className="px-3 py-2 text-left">SINAVNOTU</th></tr></thead><tbody><tr><td className="px-3 py-2">233301101</td><td className="px-3 py-2">Örnek Öğrenci</td><td className="px-3 py-2">78</td></tr></tbody></table></div><input type="file" accept=".xlsx" onChange={event => setProjectFile(event.target.files?.[0] ?? null)} className="mt-5 block w-full rounded-lg border border-slate-200 p-3 text-sm" /><div className="mt-5 flex justify-end gap-3"><Button variant="ghost" onClick={() => { setProjectOpen(false); setProjectFile(null); }}>İptal</Button><Button disabled={!projectFile || projectMutation.isPending} onClick={() => { if (!projectFile) return; projectMutation.mutate(projectFile, { onSuccess: () => { setProjectOpen(false); setProjectFile(null); } }); }}>Notları Yükle</Button></div></Modal></div>;
}

interface GradeRowViewProps {
  row: GradeRow;
  openEnded: boolean;
  rawEditable: boolean;
  selected: boolean;
  draftValue: string;
  onToggle: () => void;
  onDraftChange: (value: string) => void;
  onSave: () => void;
}

function GradeRowView({ row, openEnded, rawEditable, selected, draftValue, onToggle, onDraftChange, onSave }: GradeRowViewProps) {
  const absent = row.status === 'Absent';
  const incomplete = row.status === 'Incomplete';
  const scoreInput = (label: string, disabled: boolean, value: string) => (
    <input aria-label={`${row.studentNumber} ${label}`} disabled={disabled} value={value} onChange={event => onDraftChange(event.target.value)} onBlur={onSave} className="w-24 rounded-lg border border-amber-100 bg-amber-50 px-3 py-2 text-center font-semibold text-amber-700 outline-none focus:border-brand-400 disabled:text-slate-400" />
  );
  return (
    <tr className="border-t border-slate-100">
      <td className="px-4 py-3"><input type="checkbox" checked={selected} disabled={absent || incomplete} onChange={onToggle} /></td>
      <td className="px-4 py-3 text-slate-600">{row.studentNumber}</td>
      <td className="px-4 py-3 font-medium text-ink">
        {row.studentName}
        {incomplete && <span className="ml-2 inline-flex rounded-full bg-amber-50 px-2 py-0.5 text-xs font-semibold text-amber-700">{gradeStatusLabels.Incomplete}</span>}
      </td>
      <td className="px-4 py-3 text-center">
        {rawEditable
          ? scoreInput('ham puan', false, draftValue)
          : <span className="inline-flex min-w-10 justify-center rounded-lg bg-slate-100 px-3 py-2 text-slate-500">{absent ? '-1' : formatScore(row.rawScore)}</span>}
      </td>
      {!openEnded && <td className="px-4 py-3 text-center text-slate-600">{absent ? '-' : formatScore(row.scaledScore)}</td>}
      <td className="px-4 py-3 text-center text-slate-500">{row.projectScore !== null ? `Proje: ${formatScore(row.projectScore)}` : row.adjustmentAmount !== 0 ? formatScore(row.adjustmentAmount) : '-'}</td>
      <td className="px-4 py-3 text-center">
        {openEnded
          ? <span className="font-semibold text-amber-700">{absent ? '-1' : formatScore(row.adjustedScore)}</span>
          : scoreInput('nihai not', absent || incomplete, absent ? '-1' : draftValue)}
        {row.isManuallyAdjusted && <span title="Elle düzeltildi" className="ml-2 inline-flex rounded-full bg-brand-100 px-2 py-0.5 text-xs font-semibold text-brand-700">Elle</span>}
      </td>
      <td className="px-4 py-3 text-center">{row.letterGrade ? <span className="inline-flex min-w-12 justify-center rounded-full bg-amber-100 px-3 py-1 font-semibold text-amber-800">{row.letterGrade}</span> : '—'}</td>
    </tr>
  );
}

function storedDrafts(rows: GradeRow[], openEnded: boolean): Record<string, string> {
  return Object.fromEntries(rows
    .map(row => ({ id: row.importedStudentId, score: openEnded ? row.rawScore : row.adjustedScore }))
    .filter(item => item.score !== null)
    .map(item => [item.id, String(item.score)]));
}

function missingScore(row: GradeRow) {
  return row.status === 'Incomplete' ? gradeStatusLabels.Incomplete : '-1';
}

function Stat({ label, value }: { label: string; value: string }) { return <div><p className="text-sm text-slate-500">{label}</p><p className="mt-2 text-xl font-medium text-ink">{value}</p></div>; }
function formatScore(value: number | null) { return value === null ? '-' : Number.isInteger(value) ? String(value) : value.toFixed(1); }
