// Ayrıştırılan soruların metin, şık, cevap ve puanını düzenletip onaylatır; okunamayan alanları gerekçesiyle gösterir.
import { CircleAlert } from 'lucide-react';
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { LoadingState } from '../../components/ui/State';
import { useOutcomeSuggestionStatus } from '../../hooks/useOutcomeSuggestions';
import { useAiParseQuestionPaper, useApproveQuestionPaper, useQuestionPaperPreview } from '../../hooks/useQuestionPapers';
import type { ApprovedQuestion, ParsedPaperQuestion, QuestionPaper, QuestionPaperAiParse, QuestionPaperParseResult } from '../../types/api';
import { answerOptions } from './answerKeyState';
import { describeDraftError, toApprovedQuestions, toDrafts, type PaperQuestionDraft } from './questionPaperState';

interface ReviewProps {
  examId: string;
  paper: QuestionPaper;
  approvedQuestions: ApprovedQuestion[] | null;
  readOnly: boolean;
  onClose: () => void;
}

interface AiControl {
  configured: boolean;
  statusMessage: string | null;
  emphasized: boolean;
  pending: boolean;
  error: string | null;
  onParse: () => void;
}

export function QuestionPaperReview(props: ReviewProps) {
  const previewQuery = useQuestionPaperPreview(props.examId, props.paper.id);
  const statusQuery = useOutcomeSuggestionStatus(props.examId);
  const aiMutation = useAiParseQuestionPaper(props.examId, props.paper.id);
  const [ai, setAi] = useState<QuestionPaperAiParse | null>(null);

  if (previewQuery.isLoading) return <LoadingState label="Ayrıştırma sonucu yükleniyor..." />;
  if (previewQuery.isError || !previewQuery.data) {
    return (
      <div role="alert" className="flex flex-wrap items-center gap-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">
        <span>Ayrıştırma sonucu alınamadı.</span>
        <Button variant="secondary" onClick={() => void previewQuery.refetch()}>Tekrar Dene</Button>
      </div>
    );
  }

  const ruleResult = previewQuery.data.result;
  const status = statusQuery.data;
  const control: AiControl = {
    configured: status?.isConfigured === true,
    statusMessage: statusQuery.isError ? 'Yapay zekâ durumu alınamadı.' : status && !status.isConfigured ? status.message : null,
    emphasized: !ruleResult.parsed || ruleResult.questions.some(question => question.unreadable.length > 0),
    pending: aiMutation.isPending,
    error: aiMutation.isError ? aiMutation.error.message : null,
    onParse: () => aiMutation.mutate(undefined, { onSuccess: setAi }),
  };

  return (
    <ReviewEditor
      key={ai ? `ai-${ai.parsedAt}` : 'rule'}
      {...props}
      approvedQuestions={ai ? null : props.approvedQuestions}
      result={ai ? ai.result : ruleResult}
      ai={ai}
      control={control}
    />
  );
}

function ReviewEditor({ examId, paper, approvedQuestions, readOnly, onClose, result, ai, control }: ReviewProps & { result: QuestionPaperParseResult; ai: QuestionPaperAiParse | null; control: AiControl }) {
  const [drafts, setDrafts] = useState(() => toDrafts(result.questions, approvedQuestions));
  const [startedFromApproval] = useState(approvedQuestions !== null);
  const approveMutation = useApproveQuestionPaper(examId, paper.id);
  const draftError = describeDraftError(drafts);

  const change = (number: number, patch: Partial<PaperQuestionDraft>) => {
    approveMutation.reset();
    setDrafts(current => current.map(draft => (draft.number === number ? { ...draft, ...patch } : draft)));
  };

  return (
    <section aria-label={`Sürüm ${paper.versionNo} ayrıştırma önizlemesi`} className="grid min-w-0 gap-4 border-t border-slate-200 pt-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="font-semibold text-ink">Sürüm {paper.versionNo} ayrıştırma önizlemesi{paper.bookletCode ? ` (${paper.bookletCode} kitapçığı)` : ''}</h2>
        <Button variant="ghost" onClick={onClose}>Önizlemeyi Kapat</Button>
      </div>
      <div className="grid gap-2 rounded-lg border border-slate-200 bg-slate-50 p-3">
        <p className="text-sm font-medium text-slate-700">
          Kaynak: {ai ? `Yapay zekâ ile ayrıştırıldı (model: ${ai.model})` : 'Kural tabanlı ayrıştırma'}
        </p>
        <div className="flex flex-wrap items-center gap-3">
          <Button
            type="button"
            data-tour="paper-ai-parse"
            variant={control.emphasized ? 'primary' : 'secondary'}
            onClick={control.onParse}
            disabled={readOnly || !control.configured || control.pending}
          >
            {control.pending ? 'Yapay zekâ okuyor...' : 'Yapay Zekâ ile Ayrıştır'}
          </Button>
          <span className="text-xs text-slate-500">Sonuç siz onaylamadan cevap anahtarına geçmez.</span>
        </div>
        {control.statusMessage && <p role="note" className="text-xs text-amber-800">{control.statusMessage}</p>}
        {control.error && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{control.error}</p>}
      </div>
      {result.error && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{result.error}</p>}
      {result.warnings.length > 0 && (
        <ul aria-label="Ayrıştırma uyarıları" className="grid gap-1 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
          {result.warnings.map(warning => <li key={warning} className="flex items-start gap-2"><CircleAlert size={16} className="mt-0.5 shrink-0" />{warning}</li>)}
        </ul>
      )}
      {startedFromApproval && <p className="text-sm text-slate-600">Daha önce onayladığınız değerler gösteriliyor. Okunamadı işaretleri ilk ayrıştırmaya aittir.</p>}
      {drafts.map(draft => (
        <QuestionEditor
          key={draft.number}
          draft={draft}
          parsed={result.questions.find(question => question.number === draft.number)}
          readOnly={readOnly}
          onChange={patch => change(draft.number, patch)}
        />
      ))}
      {draftError && <p role="alert" className="rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">{draftError}</p>}
      {approveMutation.isError && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{approveMutation.error instanceof Error ? approveMutation.error.message : 'Sorular onaylanamadı.'}</p>}
      {approveMutation.isSuccess && <p role="status" className="rounded-lg border border-green-100 bg-green-50 p-3 text-sm text-green-700">Sorular onaylandı. Cevap anahtarı henüz değişmedi.</p>}
      {approveMutation.data?.suggestion && <p role="status" className="rounded-lg border border-blue-100 bg-blue-50 p-3 text-sm text-blue-800">{approveMutation.data.suggestion.message}</p>}
      <div className="flex justify-end">
        <Button onClick={() => approveMutation.mutate(toApprovedQuestions(drafts))} disabled={readOnly || draftError !== null || drafts.length === 0 || approveMutation.isPending}>
          {approveMutation.isPending ? 'Onaylanıyor...' : 'Onayla'}
        </Button>
      </div>
    </section>
  );
}

function Unreadable({ reason }: { reason?: string }) {
  if (!reason) return null;
  return <span className="block rounded border border-red-200 bg-red-50 px-2 py-1 text-xs font-semibold text-red-700">okunamadı: {reason}</span>;
}

const sourceLabels: Record<string, string> = { marked_on_paper: 'kâğıtta işaretli', answer_table: 'cevap tablosu' };

function AnswerSource({ parsed, currentAnswer }: { parsed?: ParsedPaperQuestion; currentAnswer: string }) {
  const label = parsed?.answerSource ? sourceLabels[parsed.answerSource] : undefined;
  if (!parsed || !label || !parsed.answer || parsed.answer !== currentAnswer) return null;
  const tooltip = [parsed.answerEvidence ? `Kanıt: "${parsed.answerEvidence}"` : null, parsed.answerEvidencePage ? `Sayfa ${parsed.answerEvidencePage}` : null].filter(Boolean).join(' · ');
  return <span title={tooltip || undefined} className="w-fit cursor-help rounded bg-emerald-50 px-1.5 py-0.5 text-xs font-medium text-emerald-700">{label}</span>;
}

const inputClass = 'w-full min-w-0 rounded-lg border bg-white px-3 py-2 text-sm text-ink disabled:bg-slate-50';
const borderFor = (reason?: string) => (reason ? 'border-red-300' : 'border-slate-200');

function QuestionEditor({ draft, parsed, readOnly, onChange }: { draft: PaperQuestionDraft; parsed?: ParsedPaperQuestion; readOnly: boolean; onChange: (patch: Partial<PaperQuestionDraft>) => void }) {
  const reasonOf = (field: string) => parsed?.unreadable.find(item => item.field === field)?.reason;
  const nextLabel = answerOptions.find(label => !draft.options.some(option => option.label === label));
  const prefix = `Soru ${draft.number}`;

  return (
    <fieldset disabled={readOnly} className="grid min-w-0 gap-3 rounded-xl border border-slate-200 p-4">
      <legend className="px-1 text-sm font-semibold text-ink">
        {prefix}
        {parsed?.page ? <span className="ml-2 rounded bg-slate-100 px-1.5 py-0.5 text-xs font-medium text-slate-600">Sayfa {parsed.page}</span> : null}
      </legend>
      <Unreadable reason={reasonOf('number')} />
      <Unreadable reason={reasonOf('question')} />
      <Unreadable reason={reasonOf('figure')} />
      <div className="grid gap-1">
        <label className="grid gap-1 text-xs font-medium text-slate-600">
          {prefix} metni
          <textarea rows={2} value={draft.text} onChange={event => onChange({ text: event.target.value })} className={`${inputClass} ${borderFor(reasonOf('text'))}`} />
        </label>
        <Unreadable reason={reasonOf('text')} />
      </div>
      <Unreadable reason={reasonOf('options')} />
      {draft.options.map((option, index) => (
        <div key={option.label} className="grid gap-1">
          <label className="flex items-center gap-2 text-sm font-semibold text-slate-600">
            <span aria-hidden="true">{option.label})</span>
            <input
              type="text"
              aria-label={`${prefix} ${option.label} şıkkı`}
              value={option.text}
              onChange={event => onChange({ options: draft.options.map((item, itemIndex) => (itemIndex === index ? { ...item, text: event.target.value } : item)) })}
              className={`${inputClass} font-normal ${borderFor(reasonOf(`option:${option.label}`))}`}
            />
          </label>
          <Unreadable reason={reasonOf(`option:${option.label}`)} />
        </div>
      ))}
      <div className="flex flex-wrap gap-2">
        {nextLabel && <Button type="button" variant="secondary" onClick={() => onChange({ options: [...draft.options, { label: nextLabel, text: '' }] })} aria-label={`${prefix} şık ekle`}>Şık Ekle</Button>}
        {draft.options.length > 0 && <Button type="button" variant="ghost" onClick={() => onChange({ options: draft.options.slice(0, -1) })} aria-label={`${prefix} son şıkkı kaldır`}>Son Şıkkı Kaldır</Button>}
      </div>
      <div className="grid gap-3 sm:grid-cols-2">
        <div className="grid content-start gap-1">
          <label className="grid gap-1 text-xs font-medium text-slate-600">
            {prefix} cevabı
            <select value={draft.answer} onChange={event => onChange({ answer: event.target.value })} className={`${inputClass} ${borderFor(reasonOf('answer'))}`}>
              <option value="">Boş</option>
              {answerOptions.map(answer => <option key={answer} value={answer}>{answer}</option>)}
            </select>
          </label>
          <AnswerSource parsed={parsed} currentAnswer={draft.answer} />
          <Unreadable reason={reasonOf('answer')} />
        </div>
        <div className="grid content-start gap-1">
          <label className="grid gap-1 text-xs font-medium text-slate-600">
            {prefix} puanı
            <input type="text" inputMode="decimal" value={draft.points} onChange={event => onChange({ points: event.target.value })} className={`${inputClass} ${borderFor(reasonOf('points'))}`} />
          </label>
          <Unreadable reason={reasonOf('points')} />
        </div>
      </div>
      {parsed?.notes.map(note => <p key={note} className="text-xs text-amber-700">{note}</p>)}
    </fieldset>
  );
}
