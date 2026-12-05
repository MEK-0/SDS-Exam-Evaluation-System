// Dersin döneminin yazmaya açık, kapalı, arşivlenmiş ya da türü bilinmeyen kilitli olduğunu belirler.
import { canAccessManagement } from '../app/permissions';
import { authStore } from '../services/authStore';
import { useAssessmentPlan, useCourse } from './useCourses';
import { useOrganization } from './useOrganization';

export type TermLock = 'open' | 'closed' | 'archived' | 'locked';

export function useTermLock(courseId: string) {
  const signedIn = Boolean(authStore.getToken());
  const plan = useAssessmentPlan(signedIn ? courseId : '');
  const planLocked = plan.data?.isLocked === true;
  const planStatus = plan.data?.termStatus;
  const needsLookup = planLocked && !planStatus;
  const course = useCourse(needsLookup ? courseId : '');
  const organization = useOrganization(needsLookup && canAccessManagement(authStore.getUser()));
  const term = (organization.data?.faculties ?? [])
    .flatMap(faculty => faculty.academicYears)
    .flatMap(year => year.terms)
    .find(item => item.id === course.data?.termId);

  let lock: TermLock = 'open';
  if (planLocked) {
    lock = 'locked';
    const status = planStatus ?? term?.status;
    if (status === 'Closed') lock = 'closed';
    if (status === 'Archived') lock = 'archived';
  }

  return {
    lock,
    isLoading: plan.isLoading,
    isLocked: lock !== 'open',
    canCorrect: (completed: boolean) => lock === 'open' || (lock !== 'archived' && completed),
  };
}
