// Bir raporu PDF, Excel ve Word olarak indirme düğmelerini ve indirme hatasını sunar.
import { Download } from 'lucide-react';
import { Button } from '../../components/ui/Button';
import { useDownloadReport } from '../../hooks/useExams';
import type { ReportFormat, ReportTarget } from '../../types/api';
import { downloadBlob } from '../exams/downloadBlob';

const FORMATS: Array<{ format: ReportFormat; label: string }> = [
  { format: 'pdf', label: 'PDF İndir' },
  { format: 'xlsx', label: 'Excel İndir' },
  { format: 'docx', label: 'Word İndir' },
];

export function ReportDownloads({ target, id }: { target: ReportTarget; id: string }) {
  const download = useDownloadReport();
  const start = (format: ReportFormat) => {
    download.mutate({ target, id, format }, { onSuccess: file => downloadBlob(file.blob, file.fileName) });
  };

  return (
    <div className="grid gap-2 print:hidden">
      <div className="flex flex-wrap gap-2">
        {FORMATS.map(item => (
          <Button key={item.format} variant="secondary" onClick={() => start(item.format)} disabled={download.isPending}>
            <Download size={16} /> {item.label}
          </Button>
        ))}
      </div>
      {download.isError && (
        <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{download.error.message}</p>
      )}
    </div>
  );
}
