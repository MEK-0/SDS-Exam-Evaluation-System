// Ders sayfası ve dönem değerlendirme sayfasında rapor durumunu, bölüm başkanı notunu ve gönder / geri çek işlemlerini sunar.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { Modal } from '../../components/ui/Modal';
import { useReportSubmission, useSubmitReport, useWithdrawReport } from '../../hooks/useReportSubmission';
import type { Course } from '../../types/api';
import { ReportStatusBadge } from './ReportStatusBadge';

export const SUBMIT_LOCK_WARNING = 'Gönderdikten sonra düzenleme kilitlenir; değişiklik için raporu geri çekmeniz veya bölüm başkanından revizyon istemesini beklemeniz gerekir.';

function errorText(error: unknown): string {
  return error instanceof Error ? error.message : 'İşlem tamamlanamadı.';
}

export function ReportSubmissionPanel({ course }: { course: Course }) {
  const [confirmOpen, setConfirmOpen] = useState(false);
  const [withdrawOpen, setWithdrawOpen] = useState(false);
  const submit = useSubmitReport(course.id);
  const withdraw = useWithdrawReport(course.id);
  const detail = useReportSubmission(course.id, confirmOpen);
  const sentAt = course.reportSubmittedAt ? new Date(course.reportSubmittedAt).toLocaleDateString('tr-TR') : null;

  return (
    <section aria-label="Rapor durumu" data-tour="report-status" className="grid gap-3 rounded-xl border border-slate-200 bg-white p-4">
      <div className="flex flex-wrap items-center gap-3">
        <span className="text-sm font-semibold text-slate-600">Bölüm başkanlığı raporu:</span>
        <ReportStatusBadge status={course.reportStatus} />
        {sentAt && (course.reportStatus === 'Submitted' || course.reportStatus === 'Accepted') ? <span className="text-xs text-slate-500">{sentAt}</span> : null}
        <div className="ml-auto flex flex-wrap gap-2">
          {course.canSubmitReport ? <Button onClick={() => { submit.reset(); setConfirmOpen(true); }}>Bölüm Başkanlığına Gönder</Button> : null}
          {course.canWithdrawReport ? <Button variant="secondary" onClick={() => { withdraw.reset(); setWithdrawOpen(true); }}>Geri Çek</Button> : null}
        </div>
      </div>
      {course.reportStatus === 'RevisionRequested' && course.reportRevisionNote ? (
        <div role="note" data-testid="revision-note" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">
          <p className="font-semibold">Bölüm başkanının revizyon notu</p>
          <p className="mt-1 whitespace-pre-wrap">{course.reportRevisionNote}</p>
        </div>
      ) : null}
      <Modal open={confirmOpen} title="Raporu bölüm başkanlığına gönder" onClose={() => setConfirmOpen(false)}>
        <p className="text-sm text-slate-600">Aşağıdaki raporlar bölüm başkanının erişimine açılacak:</p>
        <ul aria-label="Gönderilecek raporlar" className="mt-3 list-disc pl-5 text-sm text-ink">
          {(detail.data?.includedReports ?? ['Dönem Değerlendirmesi']).map(item => <li key={item}>{item}</li>)}
        </ul>
        <p role="note" className="mt-4 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900">{SUBMIT_LOCK_WARNING}</p>
        {submit.isError ? <p role="alert" className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{errorText(submit.error)}</p> : null}
        <div className="mt-5 flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
          <Button variant="secondary" onClick={() => setConfirmOpen(false)}>Vazgeç</Button>
          <Button disabled={submit.isPending} onClick={() => submit.mutate(undefined, { onSuccess: () => setConfirmOpen(false) })}>{submit.isPending ? 'Gönderiliyor...' : 'Gönder'}</Button>
        </div>
      </Modal>
      <ConfirmDialog
        open={withdrawOpen}
        title="Gönderimi geri çek"
        message="Rapor taslağa döner ve bölüm başkanı raporu göremez; dersi yeniden düzenleyebilirsiniz."
        confirmLabel="Geri Çek"
        pending={withdraw.isPending}
        onConfirm={() => withdraw.mutate(undefined, { onSuccess: () => setWithdrawOpen(false) })}
        onClose={() => setWithdrawOpen(false)}
      />
      {withdraw.isError ? <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{errorText(withdraw.error)}</p> : null}
    </section>
  );
}
