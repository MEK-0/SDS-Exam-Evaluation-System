// Kitapçık soru ve şık eşleme önerilerini önceden doldurulmuş olarak gösterir; öğretim elemanı düzeltip tek tek ya da toplu onaylayana kadar kaydedilmiş saymaz.
import { Check, CircleAlert, Sparkles, X } from 'lucide-react';
import { useState } from 'react';
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { useApproveBookletSuggestions, useRejectBookletSuggestions, useSuggestBookletMappings } from '../../hooks/useBookletSuggestions';
import type { ApproveBookletSuggestionInput, BookletMappingSuggestion, LearningOutcomePage } from '../../types/api';
import {
  choiceLetters,
  confidenceText,
  describeChoiceMap,
  describeSources,
  formatChoiceMap,
  isPermutation,
  parseChoiceMap,
  questionLabel,
  questionText,
  type ChoiceMapDraft,
} from './bookletSuggestions';

interface PanelProps {
  examId: string;
  page: LearningOutcomePage;
  onApplied: (page: LearningOutcomePage) => void;
}

export function BookletSuggestionPanel({ examId, page, onApplied }: PanelProps) {
  const suggestMutation = useSuggestBookletMappings(examId);
  const approveMutation = useApproveBookletSuggestions(examId);
  const rejectMutation = useRejectBookletSuggestions(examId);
  const suggestions = page.suggestions ?? [];
  const warnings = page.warnings ?? [];
  const busy = suggestMutation.isPending || approveMutation.isPending || rejectMutation.isPending;
  const error = [suggestMutation, approveMutation, rejectMutation].map(item => item.error).find((item): item is Error => item instanceof Error);
  const count = page.opticalQuestionCount || page.questionCount;

  const approve = (items: ApproveBookletSuggestionInput[]) => approveMutation.mutate(items, { onSuccess: data => onApplied(data) });
  const reject = (bookletCode: string, numbers: number[]) => rejectMutation.mutate({ bookletCode, numbers }, { onSuccess: data => onApplied(data) });
  const approveAll = () => approve(suggestions.map(item => ({
    bookletCode: item.bookletCode,
    referenceQuestionNumber: item.referenceQuestionNumber,
    bookletQuestionNumber: item.bookletQuestionNumber,
    choiceMap: item.choiceMap,
  })));
  const rejectAll = () => [...new Set(suggestions.map(item => item.bookletCode))].forEach(code => reject(code, []));

  return (
    <section aria-label="Kitapçık eşleme önerileri" data-tour="booklet-mapping-suggestions" className="mb-6 grid gap-4 rounded-xl border border-blue-100 bg-blue-50/40 p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 className="flex items-center gap-2 text-base font-semibold text-ink"><Sparkles size={18} className="text-brand-600" />Kitapçık Eşleme Önerileri</h3>
        <div className="flex flex-wrap gap-2">
          <Button variant="secondary" onClick={() => suggestMutation.mutate(undefined, { onSuccess: data => onApplied(data) })} disabled={busy}>
            {suggestMutation.isPending ? 'Öneriliyor...' : 'Eşlemeyi Öner'}
          </Button>
          {suggestions.length > 0 && <Button onClick={approveAll} disabled={busy}><Check size={16} />Tümünü Onayla</Button>}
          {suggestions.length > 0 && <Button variant="ghost" onClick={rejectAll} disabled={busy}>Tümünü Reddet</Button>}
        </div>
      </div>
      {suggestions.length === 0 && <p className="text-sm text-slate-600">Bekleyen öneri yok. İki kitapçığın sınav kâğıdı onaylandığında öneri kendiliğinden hazırlanır; yeniden üretmek için Eşlemeyi Öner düğmesini kullanın.</p>}
      {suggestions.length === 0 && page.suggestionNote && <p role="note" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">{page.suggestionNote}</p>}
      {suggestions.length > 0 && (
        <p className="text-sm text-slate-600">
          {describeSources(suggestions)} Öneriler kaydedilmiş sayılmaz; onaylayana kadar öneri olarak kalır. Tümünü Onayla önerileri olduğu gibi kaydeder, düzeltmek için satırdaki Düzelt düğmesini kullanın.
        </p>
      )}
      {warnings.length > 0 && (
        <ul aria-label="Şık eşleme uyarıları" className="grid gap-1 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
          {warnings.map(warning => <li key={warning} className="flex items-start gap-2"><CircleAlert size={16} className="mt-0.5 shrink-0" />{warning}</li>)}
        </ul>
      )}
      {error && <p role="alert" className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{error.message}</p>}
      <ul className="grid gap-3">
        {suggestions.map(item => (
          <SuggestionRow
            key={`${item.bookletCode}-${item.bookletQuestionNumber}`}
            suggestion={item}
            page={page}
            questionCount={count}
            busy={busy}
            onApprove={input => approve([input])}
            onReject={() => reject(item.bookletCode, [item.bookletQuestionNumber])}
          />
        ))}
      </ul>
    </section>
  );
}

interface RowProps {
  suggestion: BookletMappingSuggestion;
  page: LearningOutcomePage;
  questionCount: number;
  busy: boolean;
  onApprove: (input: ApproveBookletSuggestionInput) => void;
  onReject: () => void;
}

function SuggestionRow({ suggestion, page, questionCount, busy, onApprove, onReject }: RowProps) {
  const [editing, setEditing] = useState(false);
  const [number, setNumber] = useState(suggestion.bookletQuestionNumber);
  const initialMap = parseChoiceMap(suggestion.choiceMap);
  const [withMap, setWithMap] = useState(initialMap !== null);
  const [map, setMap] = useState<ChoiceMapDraft>(initialMap ?? Object.fromEntries(choiceLetters.map(letter => [letter, letter])));
  const referenceText = questionText(page, suggestion.referenceBookletCode, suggestion.referenceQuestionNumber);
  const bookletText = questionText(page, suggestion.bookletCode, number);
  const mapInvalid = withMap && !isPermutation(map);
  const label = questionLabel({ ...suggestion, bookletQuestionNumber: number });

  return (
    <li className="grid gap-3 rounded-lg border border-slate-200 bg-white p-3">
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-sm font-semibold text-ink">{label}</span>
        <Badge tone={suggestion.source === 'Ai' ? 'warning' : 'success'}>{suggestion.source === 'Ai' ? 'Yapay zekâ' : 'Metin'}</Badge>
        <span className="text-xs text-slate-500">Güven {confidenceText(suggestion.confidence)}</span>
      </div>
      {referenceText && bookletText && (
        <div className="grid gap-2 text-xs text-slate-600 sm:grid-cols-2">
          <p><span className="font-semibold">{suggestion.referenceBookletCode} {suggestion.referenceQuestionNumber}:</span> {referenceText}</p>
          <p><span className="font-semibold">{suggestion.bookletCode} {number}:</span> {bookletText}</p>
        </div>
      )}
      <p className="text-sm text-slate-700">{describeChoiceMap(suggestion.bookletCode, withMap && !mapInvalid ? formatChoiceMap(map) : null)}</p>
      {editing && (
        <div className="grid gap-3 rounded-lg border border-slate-200 bg-slate-50 p-3">
          <label className="grid max-w-xs gap-1 text-xs font-medium text-slate-600">
            {suggestion.bookletCode} kitapçığı soru numarası
            <select aria-label={`${label} kitapçık soru numarası`} value={number} onChange={event => setNumber(Number(event.target.value))} className="min-h-9 rounded-lg border border-slate-200 bg-white px-2 text-sm">
              {Array.from({ length: questionCount }, (_, index) => index + 1).map(value => <option key={value} value={value}>{value}</option>)}
            </select>
          </label>
          <label className="flex items-center gap-2 text-xs font-medium text-slate-600">
            <input type="checkbox" checked={withMap} onChange={event => setWithMap(event.target.checked)} />
            Şık eşlemesi kullan
          </label>
          {withMap && (
            <div className="flex flex-wrap gap-3">
              {choiceLetters.map(letter => (
                <label key={letter} className="grid gap-1 text-xs font-medium text-slate-600">
                  {suggestion.bookletCode} {letter} →
                  <select aria-label={`${suggestion.bookletCode} ${letter} şıkkı referans şıkkı`} value={map[letter]} onChange={event => setMap(current => ({ ...current, [letter]: event.target.value }))} className="min-h-9 rounded-lg border border-slate-200 bg-white px-2 text-sm">
                    {choiceLetters.map(target => <option key={target} value={target}>{target}</option>)}
                  </select>
                </label>
              ))}
            </div>
          )}
          {mapInvalid && <p role="alert" className="text-xs text-red-700">Şık eşlemesi A-E harflerinin bire bir eşlemesi olmalıdır; aynı şık iki kez seçilemez.</p>}
        </div>
      )}
      <div className="flex flex-wrap gap-2">
        <Button
          onClick={() => onApprove({ bookletCode: suggestion.bookletCode, referenceQuestionNumber: suggestion.referenceQuestionNumber, bookletQuestionNumber: number, choiceMap: withMap ? formatChoiceMap(map) : null })}
          disabled={busy || mapInvalid}
          aria-label={`${label} eşlemesini onayla`}
        >
          <Check size={16} />Onayla
        </Button>
        <Button variant="secondary" onClick={() => setEditing(current => !current)} aria-label={`${label} eşlemesini düzelt`}>{editing ? 'Düzeltmeyi Kapat' : 'Düzelt'}</Button>
        <Button variant="ghost" onClick={onReject} disabled={busy} aria-label={`${label} önerisini reddet`}><X size={16} />Reddet</Button>
      </div>
    </li>
  );
}
