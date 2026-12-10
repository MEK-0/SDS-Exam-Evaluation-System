/* Ders rotaları için ders adı, sınav türü ve adım içeren dinamik breadcrumb ile AppLayout sarmalar. */
import type { PropsWithChildren } from 'react';
import { useParams } from 'react-router-dom';
import { AppLayout } from '../components/layout/AppLayout';
import { EXAM_TYPE_LABELS } from '../features/exams/examTypes';
import { REPORT_LOCKED_MESSAGE, ReadOnlyNotice } from '../components/ui/ReadOnlyNotice';
import { CourseEditGuard } from '../features/exams/CourseEditGuard';
import { TermLockNotice } from '../features/exams/TermLockNotice';
import { useCourse } from '../hooks/useCourses';
import type { BreadcrumbItem } from '../types/models';

const examTypeLabels: Record<string, string> = EXAM_TYPE_LABELS;

export function buildCourseBreadcrumbs(courseId: string, courseName: string, examType: string | undefined, step: string | undefined): BreadcrumbItem[] {
  const items: BreadcrumbItem[] = [{ label: courseName, href: step || examType ? `/course/${courseId}` : undefined }];
  const examLabel = examType ? examTypeLabels[examType] : undefined;
  if (examLabel) items.push({ label: examLabel });
  if (step) items.push({ label: step });
  return items;
}

export function CourseLayout({ step, children }: PropsWithChildren<{ step?: string }>) {
  const { courseId = '', examType } = useParams();
  const { data: course } = useCourse(courseId);
  const courseName = course?.name ?? 'Ders';
  return (
    <AppLayout breadcrumbs={buildCourseBreadcrumbs(courseId, courseName, examType, step)}>
      <TermLockNotice courseId={courseId} />
      {course?.reportLocked ? <ReadOnlyNotice message={REPORT_LOCKED_MESSAGE} /> : null}
      {course && !course.canEdit && !course.reportLocked ? <ReadOnlyNotice /> : null}
      {children}
    </AppLayout>
  );
}

export function WriteCourseLayout({ step, children }: PropsWithChildren<{ step?: string }>) {
  const { courseId = '' } = useParams();
  return (
    <CourseLayout step={step}>
      <CourseEditGuard courseId={courseId}>{children}</CourseEditGuard>
    </CourseLayout>
  );
}
