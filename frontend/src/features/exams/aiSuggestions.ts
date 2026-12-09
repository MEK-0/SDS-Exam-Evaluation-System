// Yapay zekâ ÖÇ önerilerini eşleştirme tablosuna uygulayan, kodları çözen ve ilk kullanım onayını saklayan saf yardımcıları sağlar.
import type { LearningOutcome, LearningOutcomeQuestionMapping, OutcomeSuggestion } from '../../types/api';
import { outcomeIdsOfQuestion, shareKey, splitEqually, type ShareValues } from './outcomeShares';

export const AI_INFO_NOTE = "Soru metinleri ve ders ÖÇ'leri Google Gemini'ye gönderilir. Öğrenci bilgisi gönderilmez. Ücretsiz katmanda Google verileri model geliştirmede kullanabilir.";

export function consentKey(userId: string): string {
  return `sds.aiConsent.${userId}`;
}

export function hasAiConsent(userId: string | undefined): boolean {
  if (!userId) return false;
  return window.localStorage.getItem(consentKey(userId)) === '1';
}

export function saveAiConsent(userId: string | undefined): void {
  if (userId) window.localStorage.setItem(consentKey(userId), '1');
}

export function suggestedOutcomeIds(suggestion: OutcomeSuggestion, outcomes: LearningOutcome[]): string[] {
  const wanted = suggestion.outcomeCodes.map(code => code.trim().toLowerCase());
  return outcomes.filter(outcome => wanted.includes(outcome.code.trim().toLowerCase())).map(outcome => outcome.id);
}

export function suggestionPairs(suggestions: OutcomeSuggestion[], outcomes: LearningOutcome[]): Map<string, OutcomeSuggestion> {
  const pairs = new Map<string, OutcomeSuggestion>();
  for (const suggestion of suggestions) {
    for (const id of suggestedOutcomeIds(suggestion, outcomes)) pairs.set(shareKey(id, suggestion.questionNumber), suggestion);
  }
  return pairs;
}

export interface AcceptResult {
  mappings: LearningOutcomeQuestionMapping[];
  shares: ShareValues;
  accepted: number;
  changed: number;
}

function sameSet(first: string[], second: string[]): boolean {
  return first.length === second.length && first.every(item => second.includes(item));
}

export function acceptSuggestions(
  mappings: LearningOutcomeQuestionMapping[],
  shares: ShareValues,
  outcomes: LearningOutcome[],
  suggestions: OutcomeSuggestion[],
): AcceptResult {
  let nextMappings = mappings.map(item => ({ ...item, questionNumbers: [...item.questionNumbers] }));
  const nextShares = { ...shares };
  let accepted = 0;
  let changed = 0;
  for (const suggestion of suggestions) {
    const ids = suggestedOutcomeIds(suggestion, outcomes);
    if (ids.length === 0) continue;
    const question = suggestion.questionNumber;
    const existing = outcomeIdsOfQuestion(nextMappings, question);
    if (existing.length > 0 && !sameSet(existing, ids)) changed += 1;
    for (const outcome of outcomes) delete nextShares[shareKey(outcome.id, question)];
    nextMappings = nextMappings.map(item => ({ ...item, questionNumbers: item.questionNumbers.filter(number => number !== question) }));
    for (const id of ids) {
      const current = nextMappings.find(item => item.learningOutcomeId === id);
      if (current) current.questionNumbers = [...current.questionNumbers, question].sort((a, b) => a - b);
      else nextMappings.push({ learningOutcomeId: id, questionNumbers: [question] });
    }
    if (ids.length > 1) {
      const values = splitEqually(ids.length);
      ids.forEach((id, index) => { nextShares[shareKey(id, question)] = String(values[index]); });
    }
    accepted += 1;
  }
  return { mappings: nextMappings, shares: nextShares, accepted, changed };
}

export function confidenceLabel(value: number): string {
  return `%${Math.round(Math.min(1, Math.max(0, value)) * 100)}`;
}
