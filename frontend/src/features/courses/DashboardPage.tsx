/* Ders panosu: akademik yıl ve dönem seçici, bölüm/dönem etiketli ders kartları ve izinli rollere Yeni Ders Ekle. */
import { BookOpen, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { canAccessManagement, canCreateCourse, isDepartmentHead } from '../../app/permissions';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAcademicYears, useCourses } from '../../hooks/useCourses';
import { usePendingReviewCount } from '../../hooks/useReportSubmission';
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';
import { NewCourseModal } from './NewCourseModal';
import { openTermOptions, seasonLabel } from './termOptions';

export function DashboardPage() {
  const courses = useCourses();
  const years = useAcademicYears();
  const [chosenYearId, setChosenYearId] = useState('');
  const [chosenTermId, setChosenTermId] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const user = authStore.getUser();
  const organization = useOrganization(canAccessManagement(user));
  const pending = usePendingReviewCount(isDepartmentHead(user));
  const creatableDepartments = (organization.data?.faculties ?? []).flatMap(faculty => faculty.departments
    .filter(department => canCreateCourse(user, department))
    .map(department => ({ id: department.id, name: department.name, terms: openTermOptions(faculty) })));
  const canManage = creatableDepartments.length > 0;

  if (courses.isLoading || years.isLoading) return <LoadingState label="Dersler yükleniyor..." />;
  if (courses.isError || years.isError) {
    const reason = courses.error ?? years.error;
    return (
      <Card className="p-6">
        <EmptyState title="Dersler yüklenemedi" description={reason instanceof Error ? reason.message : 'API bağlantısı kurulamadı.'} />
        <div className="flex justify-center pb-6"><Button variant="secondary" onClick={() => { void courses.refetch(); void years.refetch(); }}>Tekrar Dene</Button></div>
      </Card>
    );
  }

  const yearList = years.data ?? [];
  const selectedYearId = chosenYearId || yearList.find(year => year.isActive)?.id || yearList[0]?.id || '';
  const yearCourses = (courses.data ?? []).filter(course => course.academicYearId === selectedYearId);
  const termOptions = new Map<string, string>();
  yearCourses.forEach(course => termOptions.set(course.termId, course.term));
  (organization.data?.faculties ?? [])
    .flatMap(faculty => faculty.academicYears)
    .filter(year => year.id === selectedYearId)
    .flatMap(year => year.terms)
    .forEach(term => {
      if (!termOptions.has(term.id)) termOptions.set(term.id, `${term.academicYear} ${seasonLabel(term.season)}`);
    });
  const selectedTermId = termOptions.has(chosenTermId) ? chosenTermId : '';
  const visibleCourses = selectedTermId ? yearCourses.filter(course => course.termId === selectedTermId) : yearCourses;

  return (
    <div className="grid gap-6">
      {isDepartmentHead(user) && pending.data ? (
        <Link to="/bolum-degerlendirmesi?durum=Submitted" data-testid="pending-review" data-tour="pending-review" className="flex items-center justify-between rounded-xl border border-sky-200 bg-sky-50 px-4 py-3 text-sm font-semibold text-sky-900 hover:border-sky-400">
          <span>İnceleme bekleyen rapor: {pending.data.count}</span>
          <span className="text-xs font-medium text-sky-700">Bölüm Değerlendirmesi sayfasına git</span>
        </Link>
      ) : null}
      <div className="flex flex-wrap items-center gap-3">
        <label htmlFor="academic-year" className="text-sm font-semibold text-slate-600">Akademik Yıl:</label>
        <select id="academic-year" className="h-11 min-w-[200px] rounded-xl border border-slate-200 bg-white px-3 text-sm" value={selectedYearId} onChange={event => setChosenYearId(event.target.value)}>
          {yearList.map(year => <option key={year.id} value={year.id}>{year.name}</option>)}
        </select>
        <label htmlFor="academic-term" className="text-sm font-semibold text-slate-600">Dönem:</label>
        <select id="academic-term" className="h-11 min-w-[200px] rounded-xl border border-slate-200 bg-white px-3 text-sm" value={selectedTermId} onChange={event => setChosenTermId(event.target.value)}>
          <option value="">Tüm Dönemler</option>
          {[...termOptions.entries()].map(([id, label]) => <option key={id} value={id}>{label}</option>)}
        </select>
      </div>
      {visibleCourses.length === 0 ? (
        <Card><EmptyState title="Bu akademik yılda ders bulunmuyor" description="Yetkiniz dahilindeki dersler burada görünecek." /></Card>
      ) : (
        <div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-3">
          {visibleCourses.map((course, index) => (
            <Link key={course.id} to={`/course/${course.id}`} data-tour={index === 0 ? 'course-card' : undefined} className="grid min-h-[150px] content-between rounded-2xl border border-slate-200 bg-white p-5 shadow-sm transition hover:border-brand-500">
              <div className="flex items-center gap-3">
                <span className="grid h-10 w-10 place-items-center rounded-xl bg-brand-500 text-slate-900"><BookOpen size={20} /></span>
                <span className="font-semibold text-ink">{course.code}</span>
              </div>
              <div className="mt-6">
                <p className="text-slate-600">{course.name}</p>
                <p className="mt-1 text-xs text-slate-400">{course.department} · {course.term}</p>
              </div>
            </Link>
          ))}
        </div>
      )}
      {canManage && (
        <>
          <Button data-tour="new-course" className="fixed bottom-6 right-6 min-h-14 rounded-full px-6 shadow-lg" onClick={() => setModalOpen(true)}><Plus size={18} /> Yeni Ders Ekle</Button>
          <NewCourseModal open={modalOpen} academicYearId={selectedYearId} departments={creatableDepartments} onClose={() => setModalOpen(false)} />
        </>
      )}
    </div>
  );
}
