// Rapor ekranlarındaki sayıları tek biçimde (tr-TR, en çok 2 hane) metne çevirir.
const FORMATTER = new Intl.NumberFormat('tr-TR', { maximumFractionDigits: 2, useGrouping: false });

export function formatNumber(value: number | null | undefined, empty = '—'): string {
  return value === null || value === undefined ? empty : FORMATTER.format(value);
}

export function formatPercent(value: number | null | undefined, empty = '—'): string {
  return value === null || value === undefined ? empty : `%${FORMATTER.format(value)}`;
}

export const INSUFFICIENT_DATA = 'Yetersiz veri';

export function formatDate(value: string | null | undefined, empty = '—'): string {
  return value ? value.split('-').reverse().join('.') : empty;
}
