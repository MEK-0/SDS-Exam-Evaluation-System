// Sınav sihirbazının ilk adımında soru dosyası yükleme, sürüm listesi, indirme ve önizlemeye geçişi sunar.
import { ChevronDown, Download, FileText, Upload } from 'lucide-react';
import { useRef, useState, type ReactNode } from 'react';
import { useParams } from 'react-router-dom';
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useExam } from '../../hooks/useExams';
import { useDownloadQuestionPaper, useQuestionPapers, useUploadQuestionPaper } from '../../hooks/useQuestionPapers';
import { useTermLock } from '../../hooks/useTermLock';
import type { BookletPaperStatus, QuestionPaper, QuestionPaperApproval } from '../../types/api';
import { downloadBlob } from './downloadBlob';
import { QuestionPaperReview } from './QuestionPaperReview';
import { describeFileError, describeSource } from './questionPaperState';

export function QuestionPaperSection({ examId, bordered = true }: { examId: string; bordered?: boolean }) {
  const [open, setOpen] = useState(false);
  const Wrapper = bordered ? CardWrapper : PlainWrapper;
  return (
    <Wrapper>
      <button type="button" aria-expanded={open} onClick={() => setOpen(current => !current)} className="flex w-full items-center justify-between gap-3 text-left">
        <span className="flex items-center gap-3 text-lg font-semibold text-ink">
          <FileText size={18} className="shrink-0 text-brand-600" />
          Sınav Kağıdı (isteğe bağlı)
        </span>
        <ChevronDown size={18} className={open ? 'rotate-180' : ''} />
      </button>
      {open && <QuestionPaperPanel examId={examId} />}
    </Wrapper>
  );
}

function CardWrapper({ children }: { children: ReactNode }) {
  return <Card className="p-5 sm:p-8">{children}</Card>;
}

function PlainWrapper({ children }: { children: ReactNode }) {
  return <section aria-label="Sınav Kağıdı" className="mt-6 border-t border-slate-200 pt-5">{children}</section>;
}

function QuestionPaperPanel({ examId }: { examId: string }) {
  const input = useRef<HTMLInputElement>(null);
  const [fileError, setFileError] = useState<string | null>(null);
  const [reviewedId, setReviewedId] = useState('');
  const [selectedBooklet, setSelectedBooklet] = useState('');
  const examQuery = useExam(examId);
  const listQuery = useQuestionPapers(examId);
  const uploadMutation = useUploadQuestionPaper(examId);
  const downloadMutation = useDownloadQuestionPaper(examId);
  const completed = examQuery.data?.status === 'Completed';
  const { courseId = '' } = useParams();
  const { isLocked } = useTermLock(courseId);

  const upload = (file: File | undefined, bookletCode: string | undefined) => {
    if (!file) return;
    const error = describeFileError(file);
    setFileError(error);
    uploadMutation.reset();
    if (error) return;
    uploadMutation.mutate({ file, bookletCode }, { onSuccess: data => setReviewedId(data.paper.id) });
  };

  const download = (paper: QuestionPaper) => {
    downloadMutation.mutate(paper.id, { onSuccess: blob => downloadBlob(blob, paper.fileName) });
  };

  if (listQuery.isLoading) return <LoadingState label="Sınav kağıtları yükleniyor..." />;
  if (listQuery.isError || !listQuery.data) {
    return (
      <div role="alert" className="mt-4 flex flex-wrap items-center gap-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
        <span>Sınav kağıtları alınamadı.</span>
        <Button variant="secondary" onClick={() => void listQuery.refetch()}>Tekrar Dene</Button>
      </div>
    );
  }

  const { papers, approval } = listQuery.data;
  const booklets = listQuery.data.booklets ?? [];
  const multiple = booklets.length > 1;
  const uploadBooklet = multiple ? (booklets.some(item => item.bookletCode === selectedBooklet) ? selectedBooklet : booklets[0].bookletCode) : undefined;
  const approvals = [approval, ...booklets.map(item => item.approval)].filter((item): item is QuestionPaperApproval => item !== null);
  const reviewed = papers.find(paper => paper.id === reviewedId);
  const reviewedApproval = approvals.find(item => item.questionPaperId === reviewed?.id) ?? null;
  const uploadError = uploadMutation.error instanceof Error ? uploadMutation.error.message : null;

  return (
    <div className="mt-4 grid min-w-0 grid-cols-1 gap-4">
      <p className="text-sm text-slate-600">PDF veya Word (.docx) sınav kağıdı yükleyin (en çok 10 MB). Ayrıştırma sonucu siz onaylamadan kaydedilmez.</p>
      {completed && <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Sınav tamamlandığı için sınav kağıdı yüklenemez ve onaylanamaz. Mevcut sürümler indirilebilir.</p>}
      {multiple && (
        <label className="grid max-w-xs gap-1 text-sm font-semibold text-ink">
          Kitapçık
          <select
            aria-label="Sınav kağıdı kitapçığı"
            value={uploadBooklet}
            onChange={event => setSelectedBooklet(event.target.value)}
            className="min-h-10 rounded-lg border border-slate-200 bg-white px-3 text-sm font-normal"
          >
            {booklets.map(item => <option key={item.bookletCode} value={item.bookletCode}>{item.bookletCode} kitapçığı{item.isReference ? ' (referans)' : ''}</option>)}
          </select>
        </label>
      )}
      <div>
        <input
          ref={input}
          type="file"
          accept=".pdf,.docx"
          aria-label="Sınav kağıdı dosyası"
          className="hidden"
          onChange={event => {
            upload(event.target.files?.[0], uploadBooklet);
            event.currentTarget.value = '';
          }}
        />
        <Button onClick={() => input.current?.click()} disabled={completed || isLocked || examQuery.isLoading || uploadMutation.isPending}>
          <Upload size={16} />
          {uploadMutation.isPending ? 'Yükleniyor...' : multiple ? `${uploadBooklet} Kitapçığı Kâğıdı Yükle` : 'Sınav Kağıdı Yükle'}
        </Button>
      </div>
      {(fileError || uploadError) && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{fileError ?? uploadError}</p>}
      {downloadMutation.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">Sınav kağıdı indirilemedi. Yeniden deneyin.</p>}
      {!multiple && approval && <ApprovalNotice approval={approval} />}
      {papers.length === 0 && <EmptyState title="Sınav kağıdı yok" description="Bu sınav için henüz sınav kağıdı yüklenmedi." />}
      {papers.length > 0 && !multiple && <PaperList papers={papers} downloadPending={downloadMutation.isPending} onReview={setReviewedId} onDownload={download} />}
      {multiple && booklets.map(item => (
        <BookletGroup key={item.bookletCode} status={item} papers={papers.filter(paper => paper.bookletCode === item.bookletCode)} downloadPending={downloadMutation.isPending} onReview={setReviewedId} onDownload={download} />
      ))}
      {reviewed && (
        <QuestionPaperReview
          key={reviewed.id}
          examId={examId}
          paper={reviewed}
          approvedQuestions={reviewedApproval?.questions ?? null}
          readOnly={completed || isLocked}
          onClose={() => setReviewedId('')}
        />
      )}
    </div>
  );
}

interface ListProps {
  papers: QuestionPaper[];
  downloadPending: boolean;
  onReview: (paperId: string) => void;
  onDownload: (paper: QuestionPaper) => void;
}

function ApprovalNotice({ approval }: { approval: QuestionPaperApproval }) {
  return <p className="rounded-lg border border-green-100 bg-green-50 p-3 text-sm text-green-700">Onaylı sorular: {approval.versionNo}. sürüm, {approval.questions.length} soru ({approval.approvedByName}, {formatDate(approval.approvedAt)}). Kaynak: {describeSource(approval.source, approval.aiModel)}. Cevap Anahtarı adımında kitapçığa aktarabilirsiniz.</p>;
}

function BookletGroup({ status, papers, ...list }: { status: BookletPaperStatus } & ListProps) {
  const state = status.approval ? 'onaylı' : status.paperCount === 0 ? 'yüklenmedi' : 'yüklendi, onaylanmadı';
  const tone = status.approval ? 'text-green-700' : 'text-slate-600';
  return (
    <section aria-label={`${status.bookletCode} kitapçığı sınav kağıtları`} className="grid gap-3 rounded-xl border border-slate-200 p-4">
      <h3 className="text-sm font-semibold text-ink">
        {status.bookletCode} kitapçığı – <span className={tone}>{state}</span>
        {status.isReference && <span className="ml-2 text-xs font-normal text-slate-500">(referans kitapçık)</span>}
      </h3>
      {status.approval && <ApprovalNotice approval={status.approval} />}
      {papers.length > 0 && <PaperList papers={papers} {...list} />}
    </section>
  );
}

function PaperList({ papers, downloadPending, onReview, onDownload }: ListProps) {
  return (
    <ul className="grid gap-3">
      {papers.map(paper => (
        <li key={paper.id} className="flex flex-col gap-3 rounded-lg border border-slate-200 p-3 sm:flex-row sm:items-center sm:justify-between">
          <div className="min-w-0">
            <p className="break-all text-sm font-semibold text-ink">Sürüm {paper.versionNo} - {paper.fileName}</p>
            <p className="mt-1 text-xs text-slate-500">{formatSize(paper.sizeBytes)} · {paper.uploadedByName} · {formatDate(paper.uploadedAt)}</p>
            {!paper.isParseable && (
              <p className="mt-2 text-xs text-red-700">
                <Badge tone="warning">Ayrıştırılamadı</Badge> {paper.parseError}
              </p>
            )}
          </div>
          <div className="flex flex-wrap gap-2">
            <Button
              variant="secondary"
              onClick={() => onReview(paper.id)}
              aria-label={paper.isParseable ? `Sürüm ${paper.versionNo} sonuçlarını incele` : `Sürüm ${paper.versionNo} yapay zekâ ile incele`}
            >
              {paper.isParseable ? 'Sonuçları İncele' : 'Yapay Zekâ ile İncele'}
            </Button>
            <Button variant="ghost" onClick={() => onDownload(paper)} disabled={downloadPending} aria-label={`Sürüm ${paper.versionNo} indir`}>
              <Download size={16} />
              İndir
            </Button>
          </div>
        </li>
      ))}
    </ul>
  );
}

function formatSize(bytes: number): string {
  return bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function formatDate(value: string): string {
  return new Date(value).toLocaleString('tr-TR', { dateStyle: 'short', timeStyle: 'short' });
}
