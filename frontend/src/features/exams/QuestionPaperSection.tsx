// Sınav sihirbazının ilk adımında soru dosyası yükleme, sürüm listesi, indirme ve önizlemeye geçişi sunar.
import { ChevronDown, Download, FileText, Trash2, Upload } from 'lucide-react';
import { useRef, useState, type ReactNode } from 'react';
import { useParams } from 'react-router-dom';
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useExam } from '../../hooks/useExams';
import { useDeleteQuestionPaper, useDownloadQuestionPaper, useQuestionPapers, useUploadQuestionPaper } from '../../hooks/useQuestionPapers';
import { useTermLock } from '../../hooks/useTermLock';
import type { BookletPaperStatus, QuestionPaper, QuestionPaperApproval, QuestionPaperList } from '../../types/api';
import { downloadBlob } from './downloadBlob';
import { QuestionPaperReview } from './QuestionPaperReview';
import { describeFileError, describeSource } from './questionPaperState';

function bookletState(status: BookletPaperStatus): string {
  if (status.approval) return 'onaylı';
  return status.paperCount === 0 ? 'yüklenmedi' : 'yüklendi, onaylanmadı';
}

export function summarizeBooklets(list: QuestionPaperList | undefined): string {
  const booklets = list?.booklets ?? [];
  if (booklets.length < 2) return '';
  return booklets.map(item => `${item.bookletCode}: ${bookletState(item)}`).join(', ');
}

export function QuestionPaperSection({ examId, bordered = true }: { examId: string; bordered?: boolean }) {
  const [open, setOpen] = useState(true);
  const listQuery = useQuestionPapers(examId);
  const summary = summarizeBooklets(listQuery.data);
  const Wrapper = bordered ? CardWrapper : PlainWrapper;
  return (
    <Wrapper>
      <div className="flex w-full items-center justify-between gap-3">
        <button type="button" aria-expanded={open} onClick={() => setOpen(current => !current)} className="flex min-w-0 flex-1 items-center gap-3 text-left text-lg font-semibold text-ink">
          <FileText size={18} className="shrink-0 text-brand-600" />
          Sınav Kağıdı (isteğe bağlı)
          <ChevronDown size={18} className={`ml-auto shrink-0 ${open ? 'rotate-180' : ''}`} />
        </button>
      </div>
      {summary && <p aria-label="Sınav kağıdı durum özeti" className="mt-1 text-sm text-slate-600">{summary}</p>}
      {open && <QuestionPaperPanel examId={examId} />}
    </Wrapper>
  );
}

function CardWrapper({ children }: { children: ReactNode }) {
  return <Card tourId="question-paper" className="p-5 sm:p-8">{children}</Card>;
}

function PlainWrapper({ children }: { children: ReactNode }) {
  return <section aria-label="Sınav Kağıdı" data-tour="question-paper" className="mt-6 border-t border-slate-200 pt-5">{children}</section>;
}

function QuestionPaperPanel({ examId }: { examId: string }) {
  const [fileError, setFileError] = useState<string | null>(null);
  const [reviewedId, setReviewedId] = useState('');
  const [paperToDelete, setPaperToDelete] = useState<QuestionPaper | null>(null);
  const examQuery = useExam(examId);
  const listQuery = useQuestionPapers(examId);
  const uploadMutation = useUploadQuestionPaper(examId);
  const downloadMutation = useDownloadQuestionPaper(examId);
  const deleteMutation = useDeleteQuestionPaper(examId);
  const completed = examQuery.data?.status === 'Completed';
  const { courseId = '' } = useParams();
  const { isLocked } = useTermLock(courseId);

  const confirmDelete = () => {
    if (!paperToDelete) return;
    const target = paperToDelete;
    deleteMutation.mutate(target.id, {
      onSuccess: () => {
        setPaperToDelete(null);
        if (reviewedId === target.id) setReviewedId('');
      },
    });
  };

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
  const approvals = [approval, ...booklets.map(item => item.approval)].filter((item): item is QuestionPaperApproval => item !== null);
  const reviewed = papers.find(paper => paper.id === reviewedId);
  const reviewedApproval = approvals.find(item => item.questionPaperId === reviewed?.id) ?? null;
  const uploadError = uploadMutation.error instanceof Error ? uploadMutation.error.message : null;

  const pickerBusy = completed || isLocked || examQuery.isLoading || uploadMutation.isPending;
  const pendingBooklet = uploadMutation.isPending ? uploadMutation.variables?.bookletCode : undefined;

  return (
    <div className="mt-4 grid min-w-0 grid-cols-1 gap-4">
      <p className="text-sm text-slate-600">PDF veya Word (.docx) sınav kağıdı yükleyin (en çok 10 MB). Ayrıştırma sonucu siz onaylamadan kaydedilmez.</p>
      {completed && <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Sınav tamamlandığı için sınav kağıdı yüklenemez, onaylanamaz ve silinemez. Mevcut sürümler indirilebilir.</p>}
      {!multiple && (
        <div>
          <UploadButton
            label="Sınav Kağıdı Yükle"
            inputLabel="Sınav kağıdı dosyası"
            disabled={pickerBusy}
            busy={uploadMutation.isPending}
            onFile={file => upload(file, undefined)}
          />
        </div>
      )}
      {(fileError || uploadError) && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{fileError ?? uploadError}</p>}
      {downloadMutation.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">Sınav kağıdı indirilemedi. Yeniden deneyin.</p>}
      {deleteMutation.isError && !paperToDelete && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{deleteMutation.error instanceof Error ? deleteMutation.error.message : 'Sınav kağıdı silinemedi.'}</p>}
      {!multiple && approval && <ApprovalNotice approval={approval} />}
      {!multiple && papers.length === 0 && <EmptyState title="Sınav kağıdı yok" description="Bu sınav için henüz sınav kağıdı yüklenmedi." />}
      {!multiple && papers.length > 0 && <PaperList papers={papers} downloadPending={downloadMutation.isPending} deleteDisabled={completed || isLocked} onReview={setReviewedId} onDownload={download} onDelete={setPaperToDelete} />}
      {multiple && booklets.map(item => (
        <BookletGroup
          key={item.bookletCode}
          status={item}
          papers={papers.filter(paper => paper.bookletCode === item.bookletCode)}
          uploadDisabled={pickerBusy}
          uploading={pendingBooklet === item.bookletCode}
          onUpload={file => upload(file, item.bookletCode)}
          downloadPending={downloadMutation.isPending}
          deleteDisabled={completed || isLocked}
          onReview={setReviewedId}
          onDownload={download}
          onDelete={setPaperToDelete}
        />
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
      <ConfirmDialog
        open={paperToDelete !== null}
        title="Sınav kağıdını sil"
        message={deleteMessage(paperToDelete)}
        confirmLabel="Sil"
        pending={deleteMutation.isPending}
        onConfirm={confirmDelete}
        onClose={() => {
          setPaperToDelete(null);
          deleteMutation.reset();
        }}
      />
      {paperToDelete && deleteMutation.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{deleteMutation.error instanceof Error ? deleteMutation.error.message : 'Sınav kağıdı silinemedi.'}</p>}
    </div>
  );
}

function deleteMessage(paper: QuestionPaper | null): string {
  if (!paper) return '';
  const owner = paper.bookletCode ? ` (${paper.bookletCode} kitapçığı)` : '';
  return `Sürüm ${paper.versionNo} - ${paper.fileName}${owner} silinecek. Bu kâğıt onaylıysa onayı ve bu kitapçığa ait bekleyen eşleme önerileri de kalkar; kayıtlı eşlemeler ve cevap anahtarı değişmez. Geri alınamaz.`;
}

function UploadButton({ label, inputLabel, disabled, busy, onFile }: { label: string; inputLabel: string; disabled: boolean; busy: boolean; onFile: (file: File | undefined) => void }) {
  const input = useRef<HTMLInputElement>(null);
  return (
    <>
      <input
        ref={input}
        type="file"
        accept=".pdf,.docx"
        aria-label={inputLabel}
        className="hidden"
        onChange={event => {
          onFile(event.target.files?.[0]);
          event.currentTarget.value = '';
        }}
      />
      <Button onClick={() => input.current?.click()} disabled={disabled}>
        <Upload size={16} />
        {busy ? 'Yükleniyor...' : label}
      </Button>
    </>
  );
}

interface ListProps {
  papers: QuestionPaper[];
  downloadPending: boolean;
  deleteDisabled: boolean;
  onReview: (paperId: string) => void;
  onDownload: (paper: QuestionPaper) => void;
  onDelete: (paper: QuestionPaper) => void;
}

function ApprovalNotice({ approval }: { approval: QuestionPaperApproval }) {
  return <p className="rounded-lg border border-green-100 bg-green-50 p-3 text-sm text-green-700">Onaylı sorular: {approval.versionNo}. sürüm, {approval.questions.length} soru ({approval.approvedByName}, {formatDate(approval.approvedAt)}). Kaynak: {describeSource(approval.source, approval.aiModel)}. Cevap Anahtarı adımında kitapçığa aktarabilirsiniz.</p>;
}

interface GroupProps extends ListProps {
  status: BookletPaperStatus;
  uploadDisabled: boolean;
  uploading: boolean;
  onUpload: (file: File | undefined) => void;
}

function BookletGroup({ status, uploadDisabled, uploading, onUpload, ...list }: GroupProps) {
  const tone = status.approval ? 'text-green-700' : 'text-slate-600';
  return (
    <section aria-label={`${status.bookletCode} kitapçığı sınav kağıtları`} data-tour="paper-rows" className="grid gap-3 rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 className="text-sm font-semibold text-ink">
          {status.bookletCode} kitapçığı – <span className={tone}>{bookletState(status)}</span>
          {status.isReference && <span className="ml-2 text-xs font-normal text-slate-500">(referans kitapçık)</span>}
        </h3>
        <div>
          <UploadButton
            label={`${status.bookletCode} Kitapçığı Kâğıdı Yükle`}
            inputLabel={`${status.bookletCode} kitapçığı sınav kağıdı dosyası`}
            disabled={uploadDisabled}
            busy={uploading}
            onFile={onUpload}
          />
        </div>
      </div>
      {status.approval && <ApprovalNotice approval={status.approval} />}
      {list.papers.length > 0 && <PaperList {...list} />}
    </section>
  );
}

function PaperList({ papers, downloadPending, deleteDisabled, onReview, onDownload, onDelete }: ListProps) {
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
            <Button variant="ghost" className="text-red-700 hover:text-red-800" onClick={() => onDelete(paper)} disabled={deleteDisabled} aria-label={`Sürüm ${paper.versionNo} sil`}>
              <Trash2 size={16} />
              Sil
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
