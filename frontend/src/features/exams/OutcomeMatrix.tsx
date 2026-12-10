// Soru-öğrenme çıktısı eşleme tablosunu, pay girişini, eşit dağıtımı ve soru başına toplamı gösterir.
import type { LearningOutcomePage, LearningOutcomeQuestionMapping, OutcomeSuggestion } from '../../types/api';
import { confidenceLabel } from './aiSuggestions';
import { outcomeIdsOfQuestion, questionShareState, shareKey, splitEqually, type ShareValues } from './outcomeShares';

interface OutcomeMatrixProps {
  page: LearningOutcomePage;
  mappings: LearningOutcomeQuestionMapping[];
  shares: ShareValues;
  suggestedPairs?: Map<string, OutcomeSuggestion>;
  onChange: (mappings: LearningOutcomeQuestionMapping[], shares: ShareValues) => void;
}

export function OutcomeMatrix({ page, mappings, shares, suggestedPairs, onChange }: OutcomeMatrixProps) {
  const questions = Array.from({ length: page.questionCount }, (_, index) => index + 1);

  const toggle = (outcomeId: string, questionNumber: number) => {
    const selected = mappings.find(item => item.learningOutcomeId === outcomeId)?.questionNumbers ?? [];
    const numbers = selected.includes(questionNumber)
      ? selected.filter(item => item !== questionNumber)
      : [...selected, questionNumber].sort((a, b) => a - b);
    const nextShares = { ...shares };
    for (const outcome of page.outcomes) delete nextShares[shareKey(outcome.id, questionNumber)];
    onChange([...mappings.filter(item => item.learningOutcomeId !== outcomeId), { learningOutcomeId: outcomeId, questionNumbers: numbers }], nextShares);
  };

  const distribute = (questionNumber: number) => {
    const linked = outcomeIdsOfQuestion(mappings, questionNumber);
    const ordered = page.outcomes.filter(outcome => linked.includes(outcome.id));
    const values = splitEqually(ordered.length);
    const nextShares = { ...shares };
    ordered.forEach((outcome, index) => { nextShares[shareKey(outcome.id, questionNumber)] = String(values[index]); });
    onChange(mappings, nextShares);
  };

  return (
    <>
      <p className="mt-3 text-sm text-slate-500">Bir soru birden fazla çıktıyı ölçüyorsa puan paylarını girin; her sorunun toplamı 100 olmalıdır.</p>
      <div className="mt-4 overflow-x-auto rounded-lg border border-slate-100">
        <table className="min-w-max text-sm">
          <thead>
            <tr>
              <th className="sticky left-0 z-10 min-w-48 bg-white px-3 py-3 text-left font-semibold text-ink sm:min-w-64">Öğrenme Çıktısı</th>
              {questions.map(number => <th key={number} className="px-3 py-3 text-center font-semibold text-ink">{number}</th>)}
            </tr>
          </thead>
          <tbody>
            {page.outcomes.map(outcome => (
              <tr key={outcome.id} className="border-t border-slate-100">
                <td className="sticky left-0 max-w-64 bg-white px-3 py-3 text-slate-600 sm:max-w-md">{outcome.description}</td>
                {questions.map(number => {
                  const linked = outcomeIdsOfQuestion(mappings, number);
                  const checked = linked.includes(outcome.id);
                  const suggestion = checked ? undefined : suggestedPairs?.get(shareKey(outcome.id, number));
                  return (
                    <td
                      key={number}
                      data-suggested={suggestion ? 'true' : undefined}
                      title={suggestion ? `ÖNERİ (güven ${confidenceLabel(suggestion.confidence)}): ${suggestion.reason}` : undefined}
                      className={`px-3 py-3 text-center align-top ${suggestion ? 'bg-amber-100 ring-2 ring-inset ring-amber-300' : ''}`}
                    >
                      <input type="checkbox" checked={checked} onChange={() => toggle(outcome.id, number)} className="h-4 w-4 accent-brand-500" aria-label={`${outcome.description} soru ${number}`} />
                      {suggestion && <span className="block text-[10px] font-semibold uppercase text-amber-800">Öneri</span>}
                      {checked && linked.length > 1 && (
                        <input
                          type="text"
                          inputMode="decimal"
                          value={shares[shareKey(outcome.id, number)] ?? ''}
                          onChange={event => onChange(mappings, { ...shares, [shareKey(outcome.id, number)]: event.target.value })}
                          placeholder="%"
                          aria-label={`${outcome.description} soru ${number} puan payı`}
                          className="mt-2 block h-8 w-16 rounded-lg border border-slate-200 px-1 text-center text-sm outline-none focus:border-brand-500"
                        />
                      )}
                    </td>
                  );
                })}
              </tr>
            ))}
          </tbody>
          <tfoot>
            <tr className="border-t border-slate-200">
              <th className="sticky left-0 bg-white px-3 py-3 text-left font-semibold text-ink">Toplam pay (%)</th>
              {questions.map(number => {
                const state = questionShareState(mappings, shares, number);
                return (
                  <td key={number} className="px-3 py-3 text-center align-top">
                    <span data-testid={`share-total-${number}`} className={state.isValid ? 'font-semibold text-slate-600' : 'font-semibold text-red-700'}>{state.count === 0 ? '—' : state.total}</span>
                    {state.count > 1 && (
                      <button type="button" onClick={() => distribute(number)} aria-label={`Soru ${number} paylarını eşit dağıt`} className="mt-1 block w-full text-xs text-brand-700 hover:underline">Eşit dağıt</button>
                    )}
                  </td>
                );
              })}
            </tr>
          </tfoot>
        </table>
      </div>
    </>
  );
}
