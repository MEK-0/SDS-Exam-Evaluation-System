// Rapor gönderim durumunu (Taslak, Gönderildi, Revizyon İstendi, Kabul Edildi) renkli rozet olarak gösterir.
import type { ReportSubmissionStatus } from '../../types/api';

export const REPORT_STATUS_LABELS: Record<ReportSubmissionStatus, string> = {
  Draft: 'Taslak',
  Submitted: 'Gönderildi',
  RevisionRequested: 'Revizyon İstendi',
  Accepted: 'Kabul Edildi',
};

const TONES: Record<ReportSubmissionStatus, string> = {
  Draft: 'bg-slate-100 text-slate-700',
  Submitted: 'bg-sky-50 text-sky-700',
  RevisionRequested: 'bg-amber-50 text-amber-800',
  Accepted: 'bg-emerald-50 text-emerald-700',
};

export function ReportStatusBadge({ status }: { status: ReportSubmissionStatus }) {
  return (
    <span data-testid="report-status" className={`inline-flex rounded-full px-2.5 py-1 text-xs font-semibold ${TONES[status]}`}>
      {REPORT_STATUS_LABELS[status]}
    </span>
  );
}
