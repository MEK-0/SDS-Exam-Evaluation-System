/* Dönem raporunda sonuçların sabitlenmiş ya da sabitlenmemiş olduğunu bildirir. */
import { Lock } from 'lucide-react';
import { canAccessManagement } from '../../app/permissions';
import { useCourse } from '../../hooks/useCourses';
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';

export function FrozenTermNotice({ courseId, isFrozen, freezeNotice }: { courseId: string; isFrozen: boolean; freezeNotice?: string | null }) {
  const course = useCourse(courseId);
  const organization = useOrganization(canAccessManagement(authStore.getUser()));
  const term = (organization.data?.faculties ?? [])
    .flatMap(faculty => faculty.academicYears)
    .flatMap(year => year.terms)
    .find(item => item.id === course.data?.termId);
  if (!isFrozen) {
    if (!freezeNotice) return null;
    return <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">{freezeNotice}</p>;
  }
  const labels = { Open: 'sona ermiş', Closed: 'kapalı', Archived: 'arşivlenmiş' };
  const status = term ? labels[term.status] : 'sona ermiş';
  return (
    <p role="status" className="flex items-start gap-2 rounded-lg border border-slate-200 bg-slate-50 p-3 text-sm text-slate-700">
      <Lock size={16} className="mt-0.5 shrink-0" />
      <span>
        Sabitlenmiş sonuç: Bu dersin dönemi {status}. Sonraki not kuralı değişiklikleri bu raporu etkilemez.
        {freezeNotice ? <span className="mt-1 block">{freezeNotice}</span> : null}
      </span>
    </p>
  );
}
