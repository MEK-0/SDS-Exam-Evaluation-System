// Kitapçık eşleme önerisindeki şık eşlemesini çözer, doğrular ve ekranda gösterilecek metne çevirir.
import type { BookletMappingSuggestion, LearningOutcomePage } from '../../types/api';

export const choiceLetters = ['A', 'B', 'C', 'D', 'E'] as const;
export type ChoiceMapDraft = Record<string, string>;

export function parseChoiceMap(value: string | null | undefined): ChoiceMapDraft | null {
  if (!value) return null;
  const draft: ChoiceMapDraft = {};
  for (const part of value.split(',')) {
    const [from, to] = part.trim().toUpperCase().split('>');
    if (!from || !to) return null;
    draft[from] = to;
  }
  return isPermutation(draft) ? draft : null;
}

export function isPermutation(draft: ChoiceMapDraft): boolean {
  const targets = choiceLetters.map(letter => draft[letter]);
  return targets.every(target => choiceLetters.some(letter => letter === target)) && new Set(targets).size === choiceLetters.length;
}

export function formatChoiceMap(draft: ChoiceMapDraft): string {
  return choiceLetters.map(letter => `${letter}>${draft[letter]}`).join(',');
}

export function describeChoiceMap(bookletCode: string, value: string | null | undefined): string {
  const draft = parseChoiceMap(value);
  if (!draft) return 'Şık eşlemesi yok (şıklar aynı sırada kabul edilir)';
  return `${bookletCode}: ${choiceLetters.map(letter => `${letter}→${draft[letter]}`).join(', ')}`;
}

export function questionLabel(suggestion: BookletMappingSuggestion): string {
  return `${suggestion.referenceBookletCode} ${suggestion.referenceQuestionNumber} ↔ ${suggestion.bookletCode} ${suggestion.bookletQuestionNumber}`;
}

export function questionText(page: LearningOutcomePage, bookletCode: string, number: number): string | null {
  return page.questionTexts?.find(item => item.bookletCode === bookletCode && item.questionNumber === number)?.text ?? null;
}

export function describeSources(suggestions: BookletMappingSuggestion[]): string {
  const ai = suggestions.filter(item => item.source === 'Ai').length;
  return `${suggestions.length} öneri: ${suggestions.length - ai} metinle, ${ai} yapay zekâ ile eşleşti.`;
}

export function confidenceText(value: number): string {
  return `%${Math.round(value * 100)}`;
}
