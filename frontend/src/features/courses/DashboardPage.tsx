/* Ders panosu: akademik yıl seçici, ders kartları ve yönetim rolleri için Yeni Ders Ekle. */
import { BookOpen, Plus } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { isManagement } from '../../app/permissions';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAcademicYears, useCourses } from '../../hooks/useCourses';
import { authStore } from '../../services/authStore';
import { NewCourseModal } from './NewCourseModal';

export function DashboardPage() {
  const courses = useCourses();
  const years = useAcademicYears();
  const [chosenYearId, setChosenYearId] = useState('');
  const [modalOpen, setModalOpen] = useState(false);
  const canManage = isManagement(authStore.getUser()?.role);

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
  const selectedYear = yearList.find(year => year.id === selectedYearId);
  const visibleCourses = (courses.data ?? []).filter(course => course.academicYearId === selectedYearId);

  return (
    <div className="grid gap-6">
      <div className="flex flex-wrap items-center gap-3">
        <label htmlFor="academic-year" className="text-sm font-semibold text-slate-600">Akademik Yıl:</label>
        <select id="academic-year" className="h-11 min-w-[200px] rounded-xl border border-slate-200 bg-white px-3 text-sm" value={selectedYearId} onChange={event => setChosenYearId(event.target.value)}>
          {yearList.map(year => <option key={year.id} value={year.id}>{year.name}</option>)}
        </select>
      </div>
      {visibleCourses.length === 0 ? (
        <Card><EmptyState title="Bu akademik yılda ders bulunmuyor" description="Yetkiniz dahilindeki dersler burada görünecek." /></Card>
      ) : (
        <div className="grid gap-5 sm:grid-cols-2 xl:grid-cols-3">
          {visibleCourses.map(course => (
            <Link key={course.id} to={`/course/${course.id}`} className="grid min-h-[150px] content-between rounded-2xl border border-slate-200 bg-white p-5 shadow-sm transition hover:border-brand-500">
              <div className="flex items-center gap-3">
                <span className="grid h-10 w-10 place-items-center rounded-xl bg-brand-500 text-slate-900"><BookOpen size={20} /></span>
                <span className="font-semibold text-ink">{course.code}</span>
              </div>
              <p className="mt-6 text-slate-600">{course.name}</p>
            </Link>
          ))}
        </div>
      )}
      {canManage && (
        <>
          <Button className="fixed bottom-6 right-6 min-h-14 rounded-full px-6 shadow-lg" onClick={() => setModalOpen(true)}><Plus size={18} /> Yeni Ders Ekle</Button>
          <NewCourseModal open={modalOpen} academicYearId={selectedYearId} academicYearName={selectedYear?.name ?? ''} onClose={() => setModalOpen(false)} />
        </>
      )}
    </div>
  );
}
