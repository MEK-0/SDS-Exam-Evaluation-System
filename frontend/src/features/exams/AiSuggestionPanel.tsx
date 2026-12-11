// ÖÇ adımında "Yapay Zekâ ile Öner" düğmesini, ilk kullanım onayını ve önerilerin tek tek ya da toplu kabul/ret listesini sunar.
import { Sparkles } from 'lucide-react';
import { useState } from 'react';
import { Link } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';
import { useOutcomeSuggestionStatus, useRequestOutcomeSuggestions } from '../../hooks/useOutcomeSuggestions';
import { authStore } from '../../services/authStore';
import type { LearningOutcome, LearningOutcomeQuestionMapping, OutcomeSuggestion } from '../../types/api';
import { AI_INFO_NOTE, acceptSuggestions, confidenceLabel, hasAiConsent, saveAiConsent, suggestedOutcomeIds, type AcceptResult } from './aiSuggestions';
import type { ShareValues } from './outcomeShares';

interface AiSuggestionPanelProps {
  examId: string;
  courseId: string;
  examType: string;
  outcomes: LearningOutcome[];
  mappings: LearningOutcomeQuestionMapping[];
  shares: ShareValues;
  locked: boolean;
  suggestions: OutcomeSuggestion[];
  onSuggestionsChange: (suggestions: OutcomeSuggestion[]) => void;
  onAccept: (result: AcceptResult) => void;
}

export function AiSuggestionPanel(props: AiSuggestionPanelProps) {
  const { examId, courseId, examType, outcomes, mappings, shares, locked, suggestions, onSuggestionsChange, onAccept } = props;
  const status = useOutcomeSuggestionStatus(examId);
  const request = useRequestOutcomeSuggestions(examId);
  const [askConsent, setAskConsent] = useState(false);
  const [warning, setWarning] = useState<string | null>(null);
  const userId = authStore.getUser()?.id;
  const isConfigured = status.data?.isConfigured === true;
  const hasPaper = status.data?.hasQuestionPaper === true;
  const pending = request.isPending;
  const disabled = locked || status.isLoading || !isConfigured || !hasPaper || pending;
  const byQuestion = [...suggestions].sort((first, second) => first.questionNumber - second.questionNumber);

  const start = () => {
    setWarning(null);
    request.mutate(undefined, {
      onSuccess: result => {
        onSuggestionsChange(result.suggestions);
        setWarning(result.warning);
      },
    });
  };

  const click = () => {
    if (disabled) return;
    if (hasAiConsent(userId)) start();
    else setAskConsent(true);
  };

  const confirm = () => {
    saveAiConsent(userId);
    setAskConsent(false);
    start();
  };

  const accept = (items: OutcomeSuggestion[]) => {
    onAccept(acceptSuggestions(mappings, shares, outcomes, items));
    onSuggestionsChange(suggestions.filter(item => !items.includes(item)));
  };

  const reject = (item: OutcomeSuggestion) => onSuggestionsChange(suggestions.filter(entry => entry !== item));

  return (
    <section aria-label="Yapay zekâ önerileri" data-tour="outcome-ai-suggest" className="mt-4 rounded-lg border border-amber-200 bg-amber-50/50 p-4">
      <div className="flex flex-wrap items-center gap-3">
        <Button type="button" variant="secondary" onClick={click} disabled={disabled}>
          <Sparkles size={16} className="mr-2" />
          {pending ? 'Öneriler hazırlanıyor...' : 'Yapay Zekâ ile Öner'}
        </Button>
        <StatusNote loading={status.isLoading} isError={status.isError} isConfigured={isConfigured} hasPaper={hasPaper} message={status.data?.message ?? null} courseId={courseId} examType={examType} examId={examId} />
      </div>
      <p className="mt-2 text-xs text-slate-500">{AI_INFO_NOTE}</p>
      {request.isError ? <p role="alert" className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{request.error.message}</p> : null}
      {warning ? <p role="status" className="mt-3 rounded-lg border border-amber-200 bg-amber-100 p-3 text-sm text-amber-900">{warning}</p> : null}
      {request.isSuccess && suggestions.length === 0 && !pending ? <p className="mt-3 text-sm text-slate-600">Kabul edilecek öneri kalmadı.</p> : null}
      {byQuestion.length > 0 ? (
        <div className="mt-4">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <p className="text-sm font-semibold text-ink">{byQuestion.length} öneri · Kabul edene kadar hiçbir şey kaydedilmez</p>
            <Button type="button" onClick={() => accept(byQuestion)} disabled={locked}>Tümünü kabul et</Button>
          </div>
          <ul className="mt-3 grid gap-2">
            {byQuestion.map(item => (
              <SuggestionRow key={item.questionNumber} item={item} outcomes={outcomes} locked={locked} onAccept={() => accept([item])} onReject={() => reject(item)} />
            ))}
          </ul>
        </div>
      ) : null}
      <Modal open={askConsent} title="Yapay zekâ kullanımı" onClose={() => setAskConsent(false)}>
        <p className="text-sm text-slate-600">{AI_INFO_NOTE}</p>
        <p className="mt-2 text-sm text-slate-600">Öneriler yalnızca bir taslaktır; siz onaylamadan eşleştirme değişmez.</p>
        <div className="mt-5 flex flex-wrap justify-end gap-3">
          <Button type="button" variant="ghost" onClick={() => setAskConsent(false)}>Vazgeç</Button>
          <Button type="button" onClick={confirm}>Onayla ve Öner</Button>
        </div>
      </Modal>
    </section>
  );
}

interface StatusNoteProps {
  loading: boolean;
  isError: boolean;
  isConfigured: boolean;
  hasPaper: boolean;
  message: string | null;
  courseId: string;
  examType: string;
  examId: string;
}

function StatusNote({ loading, isError, isConfigured, hasPaper, message, courseId, examType, examId }: StatusNoteProps) {
  if (loading) return null;
  if (isError) return <span className="text-sm text-slate-600">Yapay zekâ durumu alınamadı; eşleştirmeyi elle yapabilirsiniz.</span>;
  if (!isConfigured) return <span className="text-sm text-slate-600">{message ?? 'Yapay zekâ yapılandırılmamış.'}</span>;
  if (!hasPaper) {
    return (
      <span className="text-sm text-slate-600">
        <Link className="font-medium text-brand-700 hover:underline" to={`/course/${courseId}/exam/${examType}/answer-key?examId=${examId}`}>Önce sınav kağıdı yükleyin</Link>
      </span>
    );
  }
  return null;
}

interface SuggestionRowProps {
  item: OutcomeSuggestion;
  outcomes: LearningOutcome[];
  locked: boolean;
  onAccept: () => void;
  onReject: () => void;
}

function SuggestionRow({ item, outcomes, locked, onAccept, onReject }: SuggestionRowProps) {
  const known = suggestedOutcomeIds(item, outcomes);
  const labelled = outcomes.filter(outcome => known.includes(outcome.id));
  return (
    <li className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-amber-200 bg-white p-3" title={item.reason}>
      <div className="min-w-0 flex-1">
        <p className="text-sm font-semibold text-ink">
          Soru {item.questionNumber}
          <span className="ml-2 text-xs font-normal text-slate-500">Güven {confidenceLabel(item.confidence)}</span>
        </p>
        <p className="mt-1 flex flex-wrap gap-1">
          {labelled.map(outcome => (
            <span key={outcome.id} title={outcome.description} className="rounded-full bg-amber-100 px-2 py-0.5 text-xs font-semibold text-amber-900">{outcome.code}</span>
          ))}
        </p>
        <p className="mt-1 text-xs text-slate-600">{item.reason}</p>
      </div>
      <div className="flex gap-2">
        <Button type="button" onClick={onAccept} disabled={locked} aria-label={`Soru ${item.questionNumber} önerisini kabul et`}>Kabul et</Button>
        <Button type="button" variant="ghost" onClick={onReject} aria-label={`Soru ${item.questionNumber} önerisini reddet`}>Reddet</Button>
      </div>
    </li>
  );
}
