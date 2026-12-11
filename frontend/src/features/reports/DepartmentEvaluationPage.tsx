// Bölüm başkanı ve dekana bölümündeki derslerin dönem değerlendirmesini tek tabloda gösterir, PDF ve ZIP olarak indirtir.
import { Download } from 'lucide-react';
import { useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { ReasonField, validateReason } from '../../components/ui/ReasonField';
import { Card } from '../../components/ui/Card';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOrganization } from '../../hooks/useOrganization';
import { useReviewReport } from '../../hooks/useReportSubmission';
import { useDepartmentEvaluation, useDownloadDepartmentEvaluation } from '../../hooks/useReports';
import { authStore } from '../../services/authStore';
import type { CourseEvaluationLine, DepartmentNode, FacultyNode, ReportSubmissionStatus, TermNode } from '../../types/api';
import { formatNumber, formatPercent } from '../analysis/formatNumber';
import { downloadBlob } from '../exams/downloadBlob';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';
import { REPORT_STATUS_LABELS, ReportStatusBadge } from './ReportStatusBadge';
import { usePageTour } from '../tour/usePageTour';
import { PAGE_TOURS } from '../tour/tourSteps';

function manageableDepartments(faculties: FacultyNode[], deanFacultyIds: string[], headDepartmentIds: string[]) {
  return faculties.flatMap(faculty => faculty.departments
    .filter(department => deanFacultyIds.includes(faculty.id) || headDepartmentIds.includes(department.id))
    .map(department => ({ department, faculty })));
}

function termsOf(faculty: FacultyNode): TermNode[] {
  return [...faculty.academicYears]
    .sort((first, second) => second.name.localeCompare(first.name, 'tr-TR'))
    .flatMap(year => year.terms);
}

function termLabel(term: TermNode): string {
  return `${term.academicYear} ${term.season === 'Fall' ? 'Güz' : 'Bahar'}`;
}

export function DepartmentEvaluationPage() {
  usePageTour(PAGE_TOURS.departmentEvaluation);
  const organization = useOrganization();
  const [departmentId, setDepartmentId] = useState('');
  const [termId, setTermId] = useState('');

  if (organization.isLoading) return <LoadingState label="Kurum bilgileri yükleniyor..." />;
  if (organization.isError || !organization.data) {
    return <ReportErrorCard message={organization.error?.message ?? 'Kurum bilgileri alınamadı.'} onRetry={() => organization.refetch()} />;
  }

  const user = authStore.getUser();
  const options = manageableDepartments(organization.data.faculties, user?.managedFacultyIds ?? [], user?.managedDepartmentIds ?? []);
  const selected = options.find(item => item.department.id === departmentId) ?? options[0];
  const terms = selected ? termsOf(selected.faculty) : [];
  const term = terms.find(item => item.id === termId) ?? terms.find(item => item.status === 'Open') ?? terms[0];

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      {!selected || !term ? (
        <>
          <ReportHeading title="Bölüm Değerlendirmesi" />
          <Card className="p-6">
            <EmptyState title="Gösterilecek veri yok" description="Yetkili olduğunuz bölüm ya da tanımlı dönem bulunmuyor." />
          </Card>
        </>
      ) : (
        <>
          <EvaluationView
            key={`${selected.department.id}-${term.id}`}
            department={selected.department}
            termId={term.id}
            selectors={(
              <Card className="grid gap-4 p-5 sm:grid-cols-2">
                {options.length > 1 ? (
                  <Select label="Bölüm" value={selected.department.id} onChange={event => setDepartmentId(event.target.value)}>
                    {options.map(item => <option key={item.department.id} value={item.department.id}>{item.department.name}</option>)}
                  </Select>
                ) : null}
                <Select label="Dönem" value={term.id} onChange={event => setTermId(event.target.value)}>
                  {terms.map(item => <option key={item.id} value={item.id}>{termLabel(item)}</option>)}
                </Select>
              </Card>
            )}
          />
        </>
      )}
    </div>
  );
}

const REVISION_REASON_MESSAGE = 'Revizyon için gerekçe girilmelidir.';
const STATUS_FILTERS: ReportSubmissionStatus[] = ['Draft', 'Submitted', 'RevisionRequested', 'Accepted'];

function isSent(course: CourseEvaluationLine): boolean {
  return course.reportStatus === 'Submitted' || course.reportStatus === 'Accepted';
}

function statusCell(course: CourseEvaluationLine) {
  const date = course.submittedAt && isSent(course) ? new Date(course.submittedAt).toLocaleDateString('tr-TR') : null;
  return (
    <span key="report" className="inline-flex flex-wrap items-center gap-1">
      <ReportStatusBadge status={course.reportStatus} />
      {date ? <span className="text-xs text-slate-500">({date})</span> : null}
    </span>
  );
}

interface EvaluationViewProps {
  department: DepartmentNode;
  termId: string;
  selectors: React.ReactNode;
}

function EvaluationView({ department, termId, selectors }: EvaluationViewProps) {
  const query = useDepartmentEvaluation(department.id, termId);
  const download = useDownloadDepartmentEvaluation();
  const review = useReviewReport();
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedFilter = searchParams.get('durum');
  const filter = STATUS_FILTERS.find(item => item === requestedFilter) ?? '';
  const [revisionTarget, setRevisionTarget] = useState<CourseEvaluationLine | null>(null);
  const [reason, setReason] = useState('');
  const [reasonError, setReasonError] = useState<string | null>(null);
  const data = query.data;
  const anyReady = Boolean(data?.courses.some(item => item.termEvaluationAvailable && isSent(item)));
  const visible = (data?.courses ?? []).filter(item => !filter || item.reportStatus === filter);
  const start = (courseId?: string) => {
    download.mutate({ departmentId: department.id, termId, courseId }, { onSuccess: file => downloadBlob(file.blob, file.fileName) });
  };
  const changeFilter = (value: string) => setSearchParams(value ? { durum: value } : {}, { replace: true });
  const closeRevision = () => { setRevisionTarget(null); setReason(''); setReasonError(null); };
  const sendRevision = () => {
    if (!revisionTarget) return;
    const validation = validateReason(reason, REVISION_REASON_MESSAGE);
    setReasonError(validation);
    if (validation !== null) return;
    review.requestRevision.mutate({ courseId: revisionTarget.courseId, note: reason.trim() }, { onSuccess: closeRevision });
  };
  const reviewError = review.requestRevision.error ?? review.accept.error;

  return (
    <>
      <ReportHeading
        title="Bölüm Değerlendirmesi"
        subtitle={`${department.name} bölümündeki derslerin dönem değerlendirmesi.`}
        actions={(
          <Button data-tour="dept-downloads" onClick={() => start()} disabled={!anyReady || download.isPending}>
            <Download size={16} className="mr-2" />Tümünü İndir (ZIP)
          </Button>
        )}
      />
      {selectors}
      {download.isError ? <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{download.error.message}</p> : null}
      {reviewError ? <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{reviewError.message}</p> : null}
      {query.isLoading ? <LoadingState label="Bölüm değerlendirmesi yükleniyor..." /> : null}
      {query.isError ? <ReportErrorCard message={query.error.message} onRetry={() => query.refetch()} /> : null}
      {data ? (
        <Card className="min-w-0 p-5">
          <div className="flex flex-wrap items-end justify-between gap-3">
            <h2 className="text-base font-bold text-ink">{data.departmentName} · {data.termName}</h2>
            <div className="w-full sm:w-56">
              <Select label="Rapor durumu" value={filter} onChange={event => changeFilter(event.target.value)}>
                <option value="">Tümü</option>
                {STATUS_FILTERS.map(item => <option key={item} value={item}>{REPORT_STATUS_LABELS[item]}</option>)}
              </Select>
            </div>
          </div>
          {data.courses.length === 0 ? (
            <EmptyState title="Ders yok" description="Bu dönemde bölümün dersi bulunmuyor." />
          ) : visible.length === 0 ? (
            <EmptyState title="Bu durumda ders yok" description="Seçili rapor durumuna uyan ders bulunmuyor." />
          ) : (
            <div data-tour="dept-status">
            <ReportTable
              label="Bölüm dönem değerlendirmeleri"
              columns={['Ders', 'Öğretim elemanı', 'Rapor', 'Durum', 'Ortalama', 'Başarı %', 'İşlemler']}
              rows={visible.map(course => ({
                key: course.courseId,
                cells: [
                  <p key="name" className="font-semibold text-ink">{course.courseCode} — {course.courseName}</p>,
                  course.instructors.length > 0 ? course.instructors.join(', ') : '—',
                  statusCell(course),
                  course.termEvaluationAvailable ? 'Hazır' : course.status,
                  course.termEvaluationAvailable && isSent(course) ? formatNumber(course.weightedAverage) : '—',
                  course.termEvaluationAvailable && isSent(course) ? formatPercent(course.successRate) : '—',
                  <div key="actions" className="flex flex-wrap gap-2">
                    {isSent(course) ? (
                      <Link
                        to={`/course/${course.courseId}/term-analysis`}
                        aria-label={`${course.courseCode} dönem değerlendirmesini görüntüle`}
                        className="inline-flex min-h-9 items-center rounded-md border border-slate-300 px-3 text-sm font-medium text-ink hover:bg-slate-50"
                      >
                        Görüntüle
                      </Link>
                    ) : null}
                    <Button
                      variant="secondary"
                      aria-label={`${course.courseCode} PDF indir`}
                      disabled={!course.termEvaluationAvailable || !isSent(course) || download.isPending}
                      onClick={() => start(course.courseId)}
                    >
                      PDF İndir
                    </Button>
                    {course.canReview && course.reportStatus === 'Submitted' ? (
                      <Button variant="secondary" data-tour="dept-review" aria-label={`${course.courseCode} kabul et`} disabled={review.accept.isPending} onClick={() => review.accept.mutate(course.courseId)}>Kabul Et</Button>
                    ) : null}
                    {course.canReview && isSent(course) ? (
                      <Button variant="secondary" data-tour="dept-review" aria-label={`${course.courseCode} revizyon iste`} onClick={() => { review.requestRevision.reset(); setRevisionTarget(course); }}>Revizyon İste</Button>
                    ) : null}
                  </div>,
                ],
              }))}
            />
            </div>
          )}
        </Card>
      ) : null}
      <Modal open={revisionTarget !== null} title={`Revizyon iste: ${revisionTarget?.courseCode ?? ''}`} onClose={closeRevision}>
        <p className="text-sm text-slate-600">Öğretim elemanı notunuzu görür; rapor yeniden düzenlenebilir hale gelir.</p>
        <ReasonField value={reason} onChange={value => { setReason(value); setReasonError(null); }} error={reasonError} label="Revizyon gerekçesi" />
        <div className="mt-5 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
          <Button variant="secondary" onClick={closeRevision}>Vazgeç</Button>
          <Button disabled={review.requestRevision.isPending} onClick={sendRevision}>Revizyon İste</Button>
        </div>
      </Modal>
    </>
  );
}
