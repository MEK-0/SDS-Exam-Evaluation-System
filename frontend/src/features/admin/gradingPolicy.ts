// Harf notu eşiklerinin sırasını ve vize/final ağırlık toplamını doğrulayan saf yardımcıları sunar.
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
