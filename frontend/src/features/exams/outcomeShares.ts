// Soru-öğrenme çıktısı puan paylarının doğrulamasını, eşit dağılımını ve istek gövdesini hesaplar.
import type { LearningOutcomeQuestionMapping } from '../../types/api';

export type ShareValues = Record<string, string>;

const TOTAL_HUNDREDTHS = 10000;

export function shareKey(outcomeId: string, questionNumber: number): string {
  return `${outcomeId}|${questionNumber}`;
}

export function readShares(mappings: LearningOutcomeQuestionMapping[]): ShareValues {
  const values: ShareValues = {};
  for (const mapping of mappings) {
    for (const share of mapping.shares ?? []) {
      values[shareKey(mapping.learningOutcomeId, share.questionNumber)] = String(share.sharePercent);
    }
  }
  return values;
}

export function outcomeIdsOfQuestion(mappings: LearningOutcomeQuestionMapping[], questionNumber: number): string[] {
  return mappings.filter(item => item.questionNumbers.includes(questionNumber)).map(item => item.learningOutcomeId);
}

function toHundredths(value: string | undefined): number | null {
  const text = (value ?? '').trim().replace(',', '.');
  if (!/^\d{1,3}(\.\d{1,2})?$/.test(text)) return null;
  const hundredths = Math.round(Number(text) * 100);
  return hundredths > 0 && hundredths <= TOTAL_HUNDREDTHS ? hundredths : null;
}

export interface QuestionShareState {
  count: number;
  total: number;
  isValid: boolean;
}

export function questionShareState(mappings: LearningOutcomeQuestionMapping[], shares: ShareValues, questionNumber: number): QuestionShareState {
  const ids = outcomeIdsOfQuestion(mappings, questionNumber);
  if (ids.length < 2) return { count: ids.length, total: ids.length * 100, isValid: true };
  const values = ids.map(id => toHundredths(shares[shareKey(id, questionNumber)]));
  const total = values.reduce<number>((sum, value) => sum + (value ?? 0), 0);
  const isValid = values.every(value => value !== null) && total === TOTAL_HUNDREDTHS;
  return { count: ids.length, total: total / 100, isValid };
}

export function invalidShareQuestions(mappings: LearningOutcomeQuestionMapping[], shares: ShareValues): number[] {
  const numbers = [...new Set(mappings.flatMap(item => item.questionNumbers))].sort((a, b) => a - b);
  return numbers.filter(number => !questionShareState(mappings, shares, number).isValid);
}

export function splitEqually(count: number): number[] {
  const base = Math.floor(TOTAL_HUNDREDTHS / count);
  const first = TOTAL_HUNDREDTHS - base * (count - 1);
  return Array.from({ length: count }, (_, index) => (index === 0 ? first : base) / 100);
}

export function buildMappingPayload(mappings: LearningOutcomeQuestionMapping[], shares: ShareValues): LearningOutcomeQuestionMapping[] {
  return mappings.map(mapping => {
    const entries = mapping.questionNumbers
      .filter(number => outcomeIdsOfQuestion(mappings, number).length > 1)
      .map(number => ({ questionNumber: number, value: toHundredths(shares[shareKey(mapping.learningOutcomeId, number)]) }))
      .flatMap(item => (item.value === null ? [] : [{ questionNumber: item.questionNumber, sharePercent: item.value / 100 }]));
    const base = { learningOutcomeId: mapping.learningOutcomeId, questionNumbers: mapping.questionNumbers };
    return entries.length === 0 ? base : { ...base, shares: entries };
  });
}
