/* Ders detayında sınav kayıtlarını ve dönem değerlendirme girişini yönetir. */
import { BarChart3, BookOpenCheck, FlaskConical, FolderKanban, GraduationCap, NotebookPen, RotateCcw, Timer, type LucideIcon } from 'lucide-react';
import { useMemo, useState } from 'react';
import { useNavigate, useParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { Modal } from '../../components/ui/Modal';
import { useAssessmentPlan, useCourse } from '../../hooks/useCourses';
import { useTermLock } from '../../hooks/useTermLock';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';
import { AssessmentPlanPanel } from './AssessmentPlanPanel';
import { groupNoteOf, termEvaluationHint } from './assessmentPlan';
import { AssistantsPanel } from './AssistantsPanel';
import { ExamTypeCard } from './ExamTypeCard';
import { CourseReportLinks } from '../reports/CourseReportLinks';
import { ReportStatusBadge } from '../reports/ReportStatusBadge';
import { ReportSubmissionPanel } from '../reports/ReportSubmissionPanel';
import { useCreateExam, useDeleteExam, useExams } from '../../hooks/useExams';
import type { EvaluationType, Exam, ExamType } from '../../types/api';
import { usePageTour } from '../tour/usePageTour';
import { PAGE_TOURS } from '../tour/tourSteps';

interface ExamOption {
  type: ExamType;
  label: string;
  icon: LucideIcon;
  tone: string;
}

function examOption(type: ExamType, icon: LucideIcon, tone: string): ExamOption {
  return { type, label: EXAM_TYPE_LABELS[type], icon, tone };
}

const mainExamOptions: ExamOption[] = [
  examOption('Midterm', BookOpenCheck, 'bg-blue-50 text-slate-600'),
  examOption('Final', GraduationCap, 'bg-emerald-50 text-slate-600'),
  examOption('MakeUp', RotateCcw, 'bg-orange-50 text-slate-600'),
];
const otherExamOptions: ExamOption[] = [
  examOption('Project', FolderKanban, 'bg-violet-50 text-slate-600'),
  examOption('Homework', NotebookPen, 'bg-sky-50 text-slate-600'),
  examOption('Practice', FlaskConical, 'bg-teal-50 text-slate-600'),
  examOption('Quiz', Timer, 'bg-amber-50 text-slate-600'),
];
const evaluationLabels: Record<EvaluationType, string> = { MultipleChoice: 'Çoktan Seçmeli', OpenEnded: 'Açık Uçlu', Mixed: 'Karma' };
function formatExam(exam: Exam) { const type = evaluationLabels[exam.evaluationType]; const status = exam.status === 'Completed' ? 'Tamamlandı' : 'Taslak'; return `${type} · ${status} · ${new Date(exam.createdAt).toLocaleDateString('tr-TR')}`; }
export function CoursePage() {
  usePageTour(PAGE_TOURS.course);
  const { courseId = '' } = useParams(); const navigate = useNavigate(); const { data: course, isLoading: courseLoading, isError: courseError } = useCourse(courseId); const { data: exams, isLoading: examsLoading } = useExams(courseId); const createExamMutation = useCreateExam(courseId); const deleteExamMutation = useDeleteExam(courseId); const [examToDelete, setExamToDelete] = useState<Exam | null>(null); const assessmentPlan = useAssessmentPlan(courseId); const { isLocked } = useTermLock(courseId); const [selected, setSelected] = useState<{ type: ExamType; label: string } | null>(null); const [menuFor, setMenuFor] = useState<ExamType | null>(null); const [selectionError, setSelectionError] = useState(''); const selectedExams = useMemo(() => selected ? (exams ?? []).filter(item => item.examType === selected.type) : [], [exams, selected]);
  const createDraft = async (evaluationType: EvaluationType) => { if (!selected) return; setSelectionError(''); try { const exam = await createExamMutation.mutateAsync({ examType: selected.type, evaluationType }); setSelected(null); navigate(`/course/${courseId}/exam/${selected.type}/new?examId=${exam.id}${evaluationType === 'OpenEnded' ? '&mode=open-ended' : ''}`); } catch (error) { setSelectionError(error instanceof Error ? error.message : 'Sınav oluşturulamadı.'); } };
  const editExam = (exam: Exam) => navigate(`/course/${courseId}/exam/${exam.examType}/new?examId=${exam.id}${exam.evaluationType === 'OpenEnded' ? '&mode=open-ended' : ''}`); const openAnalysis = (exam: Exam) => navigate(`/course/${courseId}/exam/${exam.examType}/analysis/${exam.id}`);
  const runExistingAction = (option: { type: ExamType; label: string }, existing: Exam[], action: 'edit' | 'analysis') => { setMenuFor(null); const candidates = action === 'analysis' ? existing.filter(item => item.status === 'Completed') : existing; if (candidates.length === 1) { if (action === 'edit') editExam(candidates[0]); else openAnalysis(candidates[0]); return; } setSelectionError(''); setSelected(option); };
  const confirmDelete = async () => {
    if (!examToDelete) return;
    setSelectionError('');
    try {
      await deleteExamMutation.mutateAsync(examToDelete.id);
      setExamToDelete(null);
    } catch (error) {
      setExamToDelete(null);
      setSelectionError(error instanceof Error ? error.message : 'Sınav silinemedi.');
    }
  };
  if (courseLoading || examsLoading) return <LoadingState label="Ders ve sınavlar yükleniyor..." />; if (courseError || !course) return <Card className="p-6"><EmptyState title="Ders yüklenemedi" description="Ders bulunamadı veya erişim yetkiniz yok." /></Card>;
  const renderExamCard = (option: ExamOption) => {
    const existing = exams?.filter(item => item.examType === option.type) ?? [];
    return (
      <ExamTypeCard
        key={option.type}
        label={option.label}
        icon={option.icon}
        tone={option.tone}
        exams={existing}
        isMenuOpen={menuFor === option.type}
        newDisabled={isLocked}
        canEdit={course.canEdit}
        groupNote={groupNoteOf(assessmentPlan.data?.groups, option.type)}
        tourId={`exam-${option.type.toLowerCase()}`}
        onToggleMenu={() => setMenuFor(menuFor === option.type ? null : option.type)}
        onNew={() => { setMenuFor(null); setSelectionError(''); setSelected(option); }}
        onEdit={() => runExistingAction(option, existing, 'edit')}
        onAnalysis={() => runExistingAction(option, existing, 'analysis')}
      />
    );
  };
  const hiddenFromManagement = !course.canEdit && (course.reportStatus === 'Draft' || course.reportStatus === 'RevisionRequested');
  if (hiddenFromManagement) {
    return (
      <div className="grid gap-6">
        <div><h1 className="text-[28px] font-semibold tracking-tight text-ink">{course.name}</h1><p className="mt-1 text-sm text-slate-500">{course.code} · {course.academicYear}</p></div>
        <div className="flex items-center gap-3"><span className="text-sm font-semibold text-slate-600">Bölüm başkanlığı raporu:</span><ReportStatusBadge status={course.reportStatus} /></div>
        <p role="status" data-testid="report-not-submitted" className="rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-900">Bu dersin raporu henüz bölüm başkanlığına gönderilmedi.</p>
        <AssistantsPanel course={course} />
      </div>
    );
  }
  return <><div className="grid gap-8"><div><h1 className="text-[28px] font-semibold tracking-tight text-ink">{course.name}</h1><p className="mt-1 text-sm text-slate-500">{course.code} · {course.academicYear}</p></div><ReportSubmissionPanel course={course} /><div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-4">{mainExamOptions.map(renderExamCard)}<Card tourId="term-evaluation" className={`min-h-[185px] border-t-4 p-6 ${course.termEvaluationAvailable ? 'border-t-brand-500' : 'border-t-transparent opacity-60'}`}><button disabled={!course.termEvaluationAvailable} onClick={() => navigate(`/course/${courseId}/term-analysis`)} className="flex h-full w-full flex-col items-center justify-between text-center disabled:cursor-not-allowed"><span className="grid h-14 w-14 place-items-center rounded-xl bg-slate-100 text-slate-500"><BarChart3 size={29} strokeWidth={1.8} /></span><h2 className="mt-4 text-base font-semibold text-slate-600">Dönem Değerlendirme</h2><p className="text-xs text-slate-400">{course.termEvaluationAvailable ? 'Dönem verilerini incele' : termEvaluationHint(assessmentPlan.data)}</p></button></Card></div><section data-tour="other-components" className="grid gap-4"><h2 className="text-lg font-semibold text-ink">Diğer Bileşenler</h2><div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-4">{otherExamOptions.map(renderExamCard)}</div></section><section className="grid gap-4"><h2 className="text-lg font-semibold text-ink">Ders Raporları</h2><CourseReportLinks courseId={courseId} /></section><AssessmentPlanPanel courseId={courseId} /><AssistantsPanel course={course} /></div><Modal open={selected !== null} title={`${selected?.label ?? ''} sınav işlemleri`} onClose={() => setSelected(null)}><p className="text-sm text-slate-500">{course.canEdit ? 'Yeni sınav oluşturabilir, mevcut sınavı düzenleyebilir veya tamamlanmış sınavın analizini açabilirsiniz.' : 'Tamamlanmış sınavın analizini açabilirsiniz.'}</p>{selectionError && <p className="mt-4 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{selectionError}</p>}<div className="mt-5 grid gap-4">{course.canEdit && <div className="rounded-xl border border-brand-100 bg-brand-50 p-4"><p className="font-semibold text-ink">Yeni Sınav Girişi</p><p className="mt-1 text-xs text-slate-500">{isLocked ? 'Dönem yazmaya kapalı olduğu için yeni sınav oluşturulamaz.' : 'Önceki sınavlardan bağımsız, boş bir sınav akışı başlatır.'}</p><div className="mt-3 flex flex-wrap gap-2"><Button onClick={() => createDraft('MultipleChoice')} disabled={isLocked || createExamMutation.isPending}>Çoktan Seçmeli</Button><Button variant="secondary" onClick={() => createDraft('OpenEnded')} disabled={isLocked || createExamMutation.isPending}>Açık Uçlu</Button><Button variant="secondary" onClick={() => createDraft('Mixed')} disabled={isLocked || createExamMutation.isPending}>Karma</Button></div></div>}{selectedExams.map(exam => <div key={exam.id} className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-200 p-4"><div><p className="font-semibold text-ink">{formatExam(exam)}</p><p className="mt-1 text-xs text-slate-500">Kayıt: {exam.id.slice(0, 8)}</p></div><div className="flex gap-2">{course.canEdit && <Button variant="secondary" onClick={() => editExam(exam)}>Sınavı Düzenle</Button>}<Button onClick={() => openAnalysis(exam)} disabled={exam.status !== 'Completed'}>Analiz</Button>{course.canEdit && exam.status !== 'Completed' && <Button variant="secondary" className="text-red-700 hover:border-red-400 hover:text-red-800" onClick={() => setExamToDelete(exam)} disabled={isLocked}>Sil</Button>}</div></div>)}</div></Modal><ConfirmDialog open={examToDelete !== null} title="Taslak sınavı sil" message="Bu taslak sınav ve yüklenen tüm verileri silinecek. Geri alınamaz." confirmLabel="Sil" pending={deleteExamMutation.isPending} onConfirm={confirmDelete} onClose={() => setExamToDelete(null)} /></>;
}
