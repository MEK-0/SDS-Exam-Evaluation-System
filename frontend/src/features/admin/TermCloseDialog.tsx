// Dönemi kapatmadan ya da arşivlemeden önce eksik bileşenli dersleri listeler ve açık onay alır.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { LoadingState } from '../../components/ui/State';
import { useCloseTerm, useTermClosePreview } from '../../hooks/useOrganization';
import type { IncompleteCourse, TermStatus } from '../../types/api';

interface TermCloseDialogProps {
  termId: string;
  status: Extract<TermStatus, 'Closed' | 'Archived'>;
  termLabel: string;
  onClose: () => void;
}

export function TermCloseDialog({ termId, status, termLabel, onClose }: TermCloseDialogProps) {
  const preview = useTermClosePreview(termId);
  const closeTerm = useCloseTerm();
  const [accepted, setAccepted] = useState(false);
  const courses = preview.data?.incompleteCourses ?? [];
  const unsubmitted = preview.data?.unsubmittedCourses ?? [];
  const needsConfirmation = courses.length > 0;
  const actionLabel = status === 'Closed' ? 'Dönemi Kapat' : 'Dönemi Arşivle';

  const submit = () => {
    closeTerm.mutate(
      { termId, status, confirmIncomplete: needsConfirmation },
      {
        onSuccess: onClose,
        onError: () => {
          setAccepted(false);
          void preview.refetch();
        },
      },
    );
  };

  return (
    <Modal open title={`${actionLabel}: ${termLabel}`} onClose={onClose}>
      <p className="text-sm text-slate-600">
        {status === 'Closed'
          ? 'Dönem kapatıldığında derslerin sonuçları sabitlenir; yalnız gerekçeli not düzeltmesi ve geri alma yapılabilir.'
          : 'Arşivlenen dönemde sınav ve not bilgileri hiçbir şekilde değiştirilemez.'}
      </p>
      {preview.isLoading && <LoadingState label="Eksik dersler kontrol ediliyor..." />}
      {preview.isError && (
        <div className="mt-4 grid justify-items-start gap-2 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
          <p role="alert">{preview.error.message}</p>
          <Button variant="secondary" onClick={() => void preview.refetch()}>Tekrar Dene</Button>
        </div>
      )}
      {unsubmitted.length > 0 && (
        <div className="mt-4 grid gap-2">
          <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Raporu gönderilmemiş dersler: {unsubmitted.length}. Bu uyarı dönemi kapatmanızı engellemez.</p>
          <ul aria-label="Raporu gönderilmemiş dersler" className="grid max-h-40 gap-1 overflow-y-auto text-sm text-slate-600">
            {unsubmitted.map(course => <li key={course.courseId}>{course.code} · {course.name} ({course.departmentName})</li>)}
          </ul>
        </div>
      )}
      {preview.data && !needsConfirmation && (
        <p className="mt-4 rounded-lg border border-emerald-200 bg-emerald-50 p-3 text-sm text-emerald-800">Eksik bileşeni olan ders yok.</p>
      )}
      {preview.data && needsConfirmation && (
        <div className="mt-4 grid gap-3">
          <p className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
            {courses.length} dersin değerlendirme bileşenleri eksik. Bu dersler "Eksik veri" durumuyla sabitlenir ve sonradan güncel kurallarla yeniden hesaplanmaz.
          </p>
          <ul aria-label="Eksik bileşenli dersler" className="grid max-h-60 gap-2 overflow-y-auto">
            {courses.map(course => <IncompleteCourseItem key={course.courseId} course={course} />)}
          </ul>
          <label className="flex items-start gap-2 text-sm font-medium text-ink">
            <input type="checkbox" checked={accepted} onChange={event => setAccepted(event.target.checked)} className="mt-1 accent-brand-500" />
            Listedeki derslerin eksik veriyle sabitlenmesini onaylıyorum.
          </label>
        </div>
      )}
      {closeTerm.isError && <p role="alert" className="mt-4 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{closeTerm.error.message}</p>}
      <div className="mt-5 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
        <Button variant="secondary" onClick={onClose}>Vazgeç</Button>
        <Button onClick={submit} disabled={!preview.data || preview.isFetching || closeTerm.isPending || (needsConfirmation && !accepted)}>
          {closeTerm.isPending ? 'Kaydediliyor...' : actionLabel}
        </Button>
      </div>
    </Modal>
  );
}

function IncompleteCourseItem({ course }: { course: IncompleteCourse }) {
  return (
    <li className="rounded-lg border border-slate-200 p-3 text-sm">
      <p className="font-semibold text-ink">{course.code} · {course.name}</p>
      <p className="mt-1 text-slate-500">{course.departmentName} · {course.studentCount} öğrenci</p>
      <p className="mt-1 text-amber-800">Eksik bileşenler: {course.missingComponentNames.join(', ')}</p>
    </li>
  );
}
