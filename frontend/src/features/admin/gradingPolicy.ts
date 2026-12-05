// Harf notu eşiklerinin sırasını, ağırlık toplamını ve yürürlüğe girebilecek dönemleri hesaplayan saf yardımcıları sunar.
import type { FacultyNode, MakeUpPolicy, TermNode } from '../../types/api';

export const THRESHOLD_KEYS = ['aaMinimum', 'baMinimum', 'bbMinimum', 'cbMinimum', 'ccMinimum', 'dcMinimum'] as const;
export type ThresholdKey = (typeof THRESHOLD_KEYS)[number];

export const THRESHOLD_LABELS: Record<ThresholdKey, string> = {
  aaMinimum: 'AA',
  baMinimum: 'BA',
  bbMinimum: 'BB',
  cbMinimum: 'CB',
  ccMinimum: 'CC',
  dcMinimum: 'DC',
};

export const THRESHOLD_ORDER_MESSAGE = 'Harf notu eşikleri büyükten küçüğe sıralı olmalı ve 0–100 arasında olmalıdır (AA > BA > BB > CB > CC > DC).';

export function parseNumber(value: string): number | null {
  if (value.trim() === '') return null;
  const parsed = Number(value);
  return Number.isFinite(parsed) ? parsed : null;
}

export function thresholdsAreValid(values: Record<ThresholdKey, string>): boolean {
  const numbers = THRESHOLD_KEYS.map(key => parseNumber(values[key]));
  if (numbers.some(item => item === null || item < 0 || item > 100)) return false;
  return numbers.every((item, index) => index === 0 || (numbers[index - 1] as number) > (item as number));
}

export function weightsTotal(midterm: string, final: string): number {
  return (parseNumber(midterm) ?? 0) + (parseNumber(final) ?? 0);
}

export const POLICY_REASON_REQUIRED_MESSAGE = 'Not kuralı sürümü için gerekçe girilmelidir.';

export const MAKE_UP_POLICY_LABELS: Record<MakeUpPolicy, string> = {
  ReplacesFinal: 'Bütünleme finalin yerine geçer',
  OnlyIfHigher: 'Bütünleme yalnız finalden yüksekse geçer',
};

export const MAKE_UP_POLICY_NOTES: Record<MakeUpPolicy, string> = {
  ReplacesFinal: 'Not: Bütünleme, final sınavının yerini alır ve aynı ağırlığa sahiptir.',
  OnlyIfHigher: 'Not: Bütünleme, yalnız final notundan yüksekse final sınavının yerini alır ve aynı ağırlığa sahiptir.',
};

export function termLabel(term: TermNode): string {
  return `${term.academicYear} ${term.season === 'Fall' ? 'Güz' : 'Bahar'}`;
}

export function selectableTerms(faculty: FacultyNode | undefined): TermNode[] {
  const terms = (faculty?.academicYears ?? []).flatMap(year => year.terms);
  const order = (term: TermNode) => `${term.academicYear}-${term.season === 'Fall' ? 0 : 1}`;
  const sorted = [...terms].sort((left, right) => order(left).localeCompare(order(right)));
  const lastBlocked = sorted.reduce((last, term, index) => (term.status === 'Open' ? last : index), -1);
  return sorted.slice(lastBlocked + 1);
}

export const OUTCOME_THRESHOLD_LABEL = 'Öğrenme çıktısı başarı eşiği (%)';
export const OUTCOME_THRESHOLD_MESSAGE = 'Öğrenme çıktısı başarı eşiği 0–100 arasında olmalıdır.';

export function outcomeThresholdIsValid(value: string): boolean {
  if (value.trim() === '') return true;
  const parsed = parseNumber(value);
  return parsed !== null && parsed >= 0 && parsed <= 100;
}
