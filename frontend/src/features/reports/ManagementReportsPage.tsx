// Yönetim kullanıcısına dönem bazında bölüm ve fakülte raporlarını sunar.
import { useState } from 'react';
import { Card } from '../../components/ui/Card';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOrganization } from '../../hooks/useOrganization';
import { useDepartmentReport, useFacultyReport } from '../../hooks/useReports';
import { authStore } from '../../services/authStore';
import type { FacultyNode, ReportTotals, TermNode } from '../../types/api';
import { formatNumber, formatPercent } from '../analysis/formatNumber';
import { ReportDownloads } from '../analysis/ReportDownloads';
import { ReportErrorCard, ReportHeading, ReportTable } from './ReportParts';

interface ReportScope {
  key: string;
  kind: 'faculty' | 'department';
  id: string;
  label: string;
  faculty: FacultyNode;
}

function buildScopes(faculties: FacultyNode[], deanFacultyIds: string[], headDepartmentIds: string[]): ReportScope[] {
  return faculties.flatMap(faculty => {
    const isDean = deanFacultyIds.includes(faculty.id);
    const departments: ReportScope[] = faculty.departments
      .filter(department => isDean || headDepartmentIds.includes(department.id))
      .map(department => ({ key: `department:${department.id}`, kind: 'department', id: department.id, label: `Bölüm raporu: ${department.name}`, faculty }));
    if (!isDean) return departments;
    const own: ReportScope = { key: `faculty:${faculty.id}`, kind: 'faculty', id: faculty.id, label: `Fakülte raporu: ${faculty.name}`, faculty };
    return [own, ...departments];
  });
}

function termsOf(faculty: FacultyNode): TermNode[] {
  return [...faculty.academicYears]
    .sort((first, second) => second.name.localeCompare(first.name, 'tr-TR'))
    .flatMap(year => year.terms);
}

function termLabel(term: TermNode): string {
  return `${term.academicYear} ${term.season === 'Fall' ? 'Güz' : 'Bahar'}`;
}

export function ManagementReportsPage() {
  const organization = useOrganization();
  const [scopeKey, setScopeKey] = useState('');
  const [termId, setTermId] = useState('');

  if (organization.isLoading) return <LoadingState label="Kurum bilgileri yükleniyor..." />;
  if (organization.isError || !organization.data) {
    return <ReportErrorCard message={organization.error?.message ?? 'Kurum bilgileri alınamadı.'} onRetry={() => organization.refetch()} />;
  }

  const user = authStore.getUser();
  const scopes = buildScopes(organization.data.faculties, user?.managedFacultyIds ?? [], user?.managedDepartmentIds ?? []);
  const scope = scopes.find(item => item.key === scopeKey) ?? scopes[0];
  const terms = scope ? termsOf(scope.faculty) : [];
  const term = terms.find(item => item.id === termId) ?? terms.find(item => item.status === 'Open') ?? terms[0];

  return (
    <div className="grid min-w-0 grid-cols-1 gap-6">
      <ReportHeading title="Kurum Raporları" subtitle="Bölüm ve fakülte raporları öğrenci kimliği içermez." />
      {!scope || !term ? (
        <Card className="p-6">
          <EmptyState title="Raporlanacak veri yok" description="Yetkili olduğunuz bölüm ya da tanımlı dönem bulunmuyor." />
        </Card>
      ) : (
        <>
          <Card className="grid gap-4 p-5 sm:grid-cols-2">
            <Select label="Rapor" value={scope.key} onChange={event => setScopeKey(event.target.value)}>
              {scopes.map(item => <option key={item.key} value={item.key}>{item.label}</option>)}
            </Select>
            <Select label="Dönem" value={term.id} onChange={event => setTermId(event.target.value)}>
              {terms.map(item => <option key={item.id} value={item.id}>{termLabel(item)}</option>)}
            </Select>
          </Card>
          {scope.kind === 'faculty'
            ? <FacultyReportView key={`${scope.id}-${term.id}`} facultyId={scope.id} termId={term.id} />
            : <DepartmentReportView key={`${scope.id}-${term.id}`} departmentId={scope.id} termId={term.id} />}
        </>
      )}
    </div>
  );
}

function DepartmentReportView({ departmentId, termId }: { departmentId: string; termId: string }) {
  const report = useDepartmentReport(departmentId, termId);

  if (report.isLoading) return <LoadingState label="Bölüm raporu yükleniyor..." />;
  if (report.isError || !report.data) {
    return <ReportErrorCard message={report.error?.message ?? 'Bölüm raporu alınamadı.'} onRetry={() => report.refetch()} />;
  }
  const data = report.data;

  return (
    <>
      <ReportDownloads target="department" id={departmentId} params={{ termId }} />
      <TotalsCard totals={data.totals} />
      <Card className="min-w-0 p-5">
        <h2 className="text-base font-bold text-ink">{data.departmentName} · {data.termName}</h2>
        <p className="mt-1 text-sm text-slate-500" data-testid="submitted-count">{data.submittedCourseCount}/{data.totalCourseCount} ders gönderildi</p>
        {data.courses.length === 0 ? (
          <EmptyState title="Ders yok" description="Bu dönemde bölümün dersi bulunmuyor." />
        ) : (
          <ReportTable
            label="Bölüm dersleri"
            columns={['Ders', 'Öğrenci', 'Değerlendirilen', 'Ortalama', 'Geçme oranı', 'Değerlendirme', 'Sabitlenme']}
            rows={data.courses.map(course => ({
              key: course.courseId,
              cells: [
                <>
                  <p className="font-semibold text-ink">{course.courseCode} — {course.courseName}</p>
                  {course.note && <p className="mt-1 max-w-[320px] text-xs text-slate-500">{course.note}</p>}
                </>,
                formatNumber(course.studentCount),
                formatNumber(course.participatingStudents),
                formatNumber(course.average),
                formatPercent(course.passRate),
                course.completionStatus,
                course.isFrozen ? 'Sabitlenmiş' : 'Sabitlenmemiş',
              ],
            }))}
          />
        )}
      </Card>
    </>
  );
}

function FacultyReportView({ facultyId, termId }: { facultyId: string; termId: string }) {
  const report = useFacultyReport(facultyId, termId);

  if (report.isLoading) return <LoadingState label="Fakülte raporu yükleniyor..." />;
  if (report.isError || !report.data) {
    return <ReportErrorCard message={report.error?.message ?? 'Fakülte raporu alınamadı.'} onRetry={() => report.refetch()} />;
  }
  const data = report.data;

  return (
    <>
      <ReportDownloads target="faculty" id={facultyId} params={{ termId }} />
      <TotalsCard totals={data.totals} />
      <Card className="min-w-0 p-5">
        <h2 className="text-base font-bold text-ink">{data.facultyName} · {data.termName}</h2>
        <p className="mt-1 text-sm text-slate-500" data-testid="submitted-count">{data.submittedCourseCount}/{data.totalCourseCount} ders gönderildi</p>
        {data.departments.length === 0 ? (
          <EmptyState title="Bölüm yok" description="Fakültede tanımlı bölüm bulunmuyor." />
        ) : (
          <ReportTable
            label="Fakülte bölümleri"
            columns={['Bölüm', 'Ders', 'Tamamlanan ders', 'Öğrenci kaydı', 'Değerlendirilen', 'Ortalama', 'Geçme oranı']}
            rows={data.departments.map(department => ({
              key: department.departmentId,
              cells: [
                department.departmentName,
                formatNumber(department.totals.courseCount),
                formatNumber(department.totals.completedCourseCount),
                formatNumber(department.totals.studentCount),
                formatNumber(department.totals.participatingStudents),
                formatNumber(department.totals.average),
                formatPercent(department.totals.passRate),
              ],
            }))}
          />
        )}
      </Card>
    </>
  );
}

function TotalsCard({ totals }: { totals: ReportTotals }) {
  const values = [
    ['Ders sayısı', formatNumber(totals.courseCount)],
    ['Değerlendirmesi tamamlanan', formatNumber(totals.completedCourseCount)],
    ['Öğrenci kaydı', formatNumber(totals.studentCount)],
    ['Değerlendirilen', formatNumber(totals.participatingStudents)],
    ['Ortalama', formatNumber(totals.average)],
    ['Geçen', formatNumber(totals.passedCount)],
    ['Geçme oranı', formatPercent(totals.passRate)],
  ];
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Toplam</h2>
      <dl className="mt-4 grid gap-4 sm:grid-cols-3 xl:grid-cols-7">
        {values.map(([label, value]) => (
          <div key={label}>
            <dt className="text-sm text-slate-500">{label}</dt>
            <dd className="mt-1 text-lg font-semibold text-ink">{value}</dd>
          </div>
        ))}
      </dl>
    </Card>
  );
}
