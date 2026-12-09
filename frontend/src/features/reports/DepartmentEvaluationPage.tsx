// Bölüm başkanı ve dekana bölümündeki derslerin dönem değerlendirmesini tek tabloda gösterir, PDF ve ZIP olarak indirtir.
import { Download } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOrganization } from '../../hooks/useOrganization';
import { useDepartmentEvaluation, useDownloadDepartmentEvaluation } from '../../hooks/useReports';
import { authStore } from '../../services/authStore';
import type { DepartmentNode, FacultyNode, TermNode } from '../../types/api';
import { formatNumber, formatPercent } from '../analysis/formatNumber';
import { downloadBlob } from '../exams/downloadBlob';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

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

interface EvaluationViewProps {
  department: DepartmentNode;
  termId: string;
  selectors: React.ReactNode;
}

function EvaluationView({ department, termId, selectors }: EvaluationViewProps) {
  const query = useDepartmentEvaluation(department.id, termId);
  const download = useDownloadDepartmentEvaluation();
  const data = query.data;
  const anyReady = Boolean(data?.courses.some(item => item.termEvaluationAvailable));
  const start = (courseId?: string) => {
    download.mutate({ departmentId: department.id, termId, courseId }, { onSuccess: file => downloadBlob(file.blob, file.fileName) });
  };

  return (
    <>
      <ReportHeading
        title="Bölüm Değerlendirmesi"
        subtitle={`${department.name} bölümündeki derslerin dönem değerlendirmesi.`}
        actions={(
          <Button onClick={() => start()} disabled={!anyReady || download.isPending}>
            <Download size={16} className="mr-2" />Tümünü İndir (ZIP)
          </Button>
        )}
      />
      {selectors}
      {download.isError ? <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{download.error.message}</p> : null}
      {query.isLoading ? <LoadingState label="Bölüm değerlendirmesi yükleniyor..." /> : null}
      {query.isError ? <ReportErrorCard message={query.error.message} onRetry={() => query.refetch()} /> : null}
      {data ? (
        <Card className="min-w-0 p-5">
          <h2 className="text-base font-bold text-ink">{data.departmentName} · {data.termName}</h2>
          {data.courses.length === 0 ? (
            <EmptyState title="Ders yok" description="Bu dönemde bölümün dersi bulunmuyor." />
          ) : (
            <ReportTable
              label="Bölüm dönem değerlendirmeleri"
              columns={['Ders', 'Öğretim elemanı', 'Durum', 'Ortalama', 'Başarı %', 'İşlemler']}
              rows={data.courses.map(course => ({
                key: course.courseId,
                cells: [
                  <p key="name" className="font-semibold text-ink">{course.courseCode} — {course.courseName}</p>,
                  course.instructors.length > 0 ? course.instructors.join(', ') : '—',
                  course.termEvaluationAvailable ? 'Hazır' : course.status,
                  course.termEvaluationAvailable ? formatNumber(course.weightedAverage) : '—',
                  course.termEvaluationAvailable ? formatPercent(course.successRate) : '—',
                  <div key="actions" className="flex flex-wrap gap-2">
                    <Link
                      to={`/course/${course.courseId}/term-analysis`}
                      aria-label={`${course.courseCode} dönem değerlendirmesini görüntüle`}
                      className="inline-flex min-h-9 items-center rounded-md border border-slate-300 px-3 text-sm font-medium text-ink hover:bg-slate-50"
                    >
                      Görüntüle
                    </Link>
                    <Button
                      variant="secondary"
                      aria-label={`${course.courseCode} PDF indir`}
                      disabled={!course.termEvaluationAvailable || download.isPending}
                      onClick={() => start(course.courseId)}
                    >
                      PDF İndir
                    </Button>
                  </div>,
                ],
              }))}
            />
          )}
        </Card>
      ) : null}
    </>
  );
}
