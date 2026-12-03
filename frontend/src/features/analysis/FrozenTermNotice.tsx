/* Kapalı veya arşiv dönemdeki ders raporunda sonuçların sabitlenmiş olduğunu bildirir. */
import { Lock } from 'lucide-react';
import { canAccessManagement } from '../../app/permissions';
import { useCourse } from '../../hooks/useCourses';
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';

export function FrozenTermNotice({ courseId }: { courseId: string }) {
  const course = useCourse(courseId);
  const organization = useOrganization(canAccessManagement(authStore.getUser()));
  const term = (organization.data?.faculties ?? [])
    .flatMap(faculty => faculty.academicYears)
    .flatMap(year => year.terms)
    .find(item => item.id === course.data?.termId);
  if (!term || term.status === 'Open') return null;
  const status = term.status === 'Closed' ? 'kapalı' : 'arşivlenmiş';
  return (
    <p role="status" className="flex items-start gap-2 rounded-lg border border-slate-200 bg-slate-50 p-3 text-sm text-slate-700">
      <Lock size={16} className="mt-0.5 shrink-0" />
      <span>Sabitlenmiş sonuç: Bu dersin dönemi {status}. Sonraki not kuralı değişiklikleri bu raporu etkilemez.</span>
    </p>
  );
}
