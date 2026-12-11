// Bir raporu PDF, Excel ve Word olarak indirme düğmelerini ve indirme hatasını sunar.
import { Download } from 'lucide-react';
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { useDownloadReport } from '../../hooks/useExams';
import type { ReportDownloadParams, ReportFormat, ReportTarget } from '../../types/api';
import { downloadBlob } from '../exams/downloadBlob';

const FORMATS: Array<{ format: ReportFormat; label: string }> = [
  { format: 'pdf', label: 'PDF İndir' },
  { format: 'xlsx', label: 'Excel İndir' },
  { format: 'docx', label: 'Word İndir' },
];

interface ReportDownloadsProps {
  target: ReportTarget;
  id: string;
  params?: ReportDownloadParams;
  anonymousDefault?: boolean;
  opticalTarget?: ReportTarget;
}

export function ReportDownloads({ target, id, params, anonymousDefault, opticalTarget }: ReportDownloadsProps) {
  const download = useDownloadReport();
  const canHide = anonymousDefault !== undefined;
  const [anonymous, setAnonymous] = useState(anonymousDefault ?? false);
  const start = (format: ReportFormat, downloadTarget: ReportTarget = target) => {
    const query = canHide ? { ...params, anonymous } : params;
    download.mutate({ target: downloadTarget, id, format, params: query }, { onSuccess: file => downloadBlob(file.blob, file.fileName) });
  };

  return (
    <div data-tour="report-downloads" className="grid gap-2 print:hidden">
      {canHide && (
        <div>
          <label className="flex items-center gap-2 text-sm font-medium text-slate-700">
            <input type="checkbox" className="h-4 w-4 accent-brand-500" checked={anonymous} onChange={event => setAnonymous(event.target.checked)} />
            Kimlik bilgilerini gizle
          </label>
          <p className="mt-1 text-xs text-slate-500">Yalnız indirilen dosyada uygulanır; ekranlarda kimlik bilgileri görünmeye devam eder.</p>
        </div>
      )}
      <div className="flex flex-wrap gap-2">
        {FORMATS.map(item => (
          <Button key={item.format} variant="secondary" onClick={() => start(item.format)} disabled={download.isPending}>
            <Download size={16} /> {item.label}
          </Button>
        ))}
        {opticalTarget && (
          <Button variant="secondary" onClick={() => start('pdf', opticalTarget)} disabled={download.isPending}>
            <Download size={16} /> Optik Görünümlü PDF
          </Button>
        )}
      </div>
      {download.isError && (
        <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{download.error.message}</p>
      )}
    </div>
  );
}
