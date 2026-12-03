// Bologna fark listesindeki kaynak, alan ve değer kodlarını Türkçe etiketlere çevirir.
import type { BolognaChangeKind, BolognaFieldChange, LearningOutcomeSource, OutcomeChangeKind } from '../../types/api';

export const SOURCE_LABELS: Record<LearningOutcomeSource, string> = {
  Migration: 'Mevcut veriden taşıma',
  Manual: 'Elle ekleme',
  Json: 'JSON dosyası',
  Excel: 'Excel dosyası',
  Live: 'Canlı Bologna sayfası',
  Snapshot: 'Kayıtlı kopya',
};

export const CHANGE_KIND_LABELS: Record<BolognaChangeKind, string> = {
  New: 'Yeni',
  Changed: 'Değişen',
  Removed: 'Kalkan',
};

export const OUTCOME_KIND_LABELS: Record<OutcomeChangeKind, string> = {
  Added: 'Eklenen çıktı',
  Changed: 'Değişen çıktı',
  Removed: 'Kalkan çıktı',
};

const FIELD_LABELS: Record<string, string> = {
  name: 'Ders adı',
  semester: 'Yarıyıl',
  season: 'Mevsim',
  ects: 'AKTS',
  credit: 'Kredi',
  type: 'Ders türü',
  coordinator: 'Koordinatör',
  isActive: 'Katalog durumu',
};

const VALUE_LABELS: Record<string, Record<string, string>> = {
  season: { Fall: 'Güz', Spring: 'Bahar' },
  type: { Compulsory: 'Zorunlu', Elective: 'Seçmeli' },
  isActive: { true: 'Aktif', false: 'Pasif' },
};

export function fieldLabel(field: string): string {
  return FIELD_LABELS[field] ?? field;
}

export function fieldValue(change: BolognaFieldChange, value: string | null): string {
  if (value === null || value === '') return '—';
  return VALUE_LABELS[change.field]?.[value] ?? value;
}

export function formatDateTime(value: string): string {
  return new Date(value).toLocaleString('tr-TR');
}
