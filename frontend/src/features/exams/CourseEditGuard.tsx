/* Sihirbazın yazma adımlarına yetkisiz (salt okunur) kullanıcıyı URL ile girerse ders sayfasına yönlendirir. */
import type { ReactNode } from 'react';
import { Navigate } from 'react-router-dom';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useCourse } from '../../hooks/useCourses';

export function CourseEditGuard({ courseId, children }: { courseId: string; children: ReactNode }) {
  const { data: course, isLoading, isError } = useCourse(courseId);
  if (isLoading) return <LoadingState label="Ders yetkisi kontrol ediliyor..." />;
  if (isError || !course) return <EmptyState title="Ders yüklenemedi" description="Ders bulunamadı veya erişim yetkiniz yok." />;
  if (!course.canEdit) return <Navigate to={`/course/${courseId}`} replace />;
  return <>{children}</>;
}
