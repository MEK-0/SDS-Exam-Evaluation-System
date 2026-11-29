// Optik form alanlarının 1 tabanlı giriş/backend ofset-uzunluk dönüşümünü, doğrulamasını ve canlı önizlemesini hesaplar.
import type { OpticalEncodingMode, OpticalTemplate, OpticalTemplateVersion, SaveOpticalTemplateRequest } from '../../types/api';

export type FieldKey = 'studentNumber' | 'examType' | 'studentName' | 'bookletType' | 'answers';
export interface FieldDraft { start: string; end: string; }
export type LayoutDraft = Record<FieldKey, FieldDraft>;
export interface BackendRange { start: number; length: number; }
export interface FieldDefinition { key: FieldKey; label: string; hint: string; required: boolean; color: string; band: string; }
export interface PreviewCell { char: string; field: FieldKey | null; position: number; }
export interface LayoutPreview { totalLength: number; answerCount: number; cells: PreviewCell[]; values: Record<FieldKey, string>; }

export const FIELD_DEFINITIONS: FieldDefinition[] = [
  { key: 'studentNumber', label: 'Öğrenci No', hint: 'Öğrencinin numarası', required: true, color: 'bg-sky-100', band: 'bg-sky-200 text-sky-900' },
  { key: 'examType', label: 'Sınav Türü', hint: 'Vize / Final / Bütünleme harfi', required: false, color: 'bg-violet-100', band: 'bg-violet-200 text-violet-900' },
  { key: 'studentName', label: 'Ad Soyad', hint: 'Öğrencinin adı ve soyadı', required: false, color: 'bg-emerald-100', band: 'bg-emerald-200 text-emerald-900' },
  { key: 'bookletType', label: 'Kitapçık', hint: 'Kitapçık türü (A, B...)', required: true, color: 'bg-amber-100', band: 'bg-amber-300 text-amber-950' },
  { key: 'answers', label: 'Cevaplar', hint: 'Sorulara verilen cevaplar', required: true, color: 'bg-pink-100', band: 'bg-pink-200 text-pink-900' },
];

export const ENCODING_OPTIONS: Array<{ value: OpticalEncodingMode; label: string }> = [
  { value: 'Auto', label: 'Otomatik' },
  { value: 'Utf8', label: 'UTF-8' },
  { value: 'Windows1254', label: 'Windows-1254' },
];

export const SAMPLE_LINE = `211100011F${'EMRE TOPLU'.padEnd(30)}A${'ABCDAABBBACBEDABCEDDAEBCDDAACB'}`;

export function toBackendRange(startOneBased: number, endOneBased: number | null): BackendRange {
  const end = endOneBased ?? startOneBased;
  return { start: startOneBased - 1, length: end - startOneBased + 1 };
}

export function fromBackendRange(start: number | null, length: number | null): FieldDraft {
  if (start === null || length === null) return { start: '', end: '' };
  const startOneBased = start + 1;
  const endOneBased = start + length;
  return { start: String(startOneBased), end: length === 1 ? '' : String(endOneBased) };
}

export function emptyDraft(): LayoutDraft {
  return {
    studentNumber: { start: '', end: '' },
    examType: { start: '', end: '' },
    studentName: { start: '', end: '' },
    bookletType: { start: '', end: '' },
    answers: { start: '', end: '' },
  };
}

export function draftFromVersion(version: OpticalTemplateVersion): LayoutDraft {
  return {
    studentNumber: fromBackendRange(version.studentNumberStart, version.studentNumberLength),
    examType: fromBackendRange(version.examTypeStart, version.examTypeLength),
    studentName: fromBackendRange(version.studentNameStart, version.studentNameLength),
    bookletType: fromBackendRange(version.bookletTypeStart, version.bookletTypeLength),
    answers: fromBackendRange(version.answersStart, version.answersLength),
  };
}

export function draftFromTemplate(template: OpticalTemplate): LayoutDraft {
  return draftFromVersion(template.currentVersion);
}

function parsePosition(value: string): number | null {
  const text = value.trim();
  if (!/^\d+$/.test(text)) return null;
  return Number(text);
}

export function resolveRange(field: FieldDraft): { start: number; end: number } | null {
  const start = parsePosition(field.start);
  if (start === null || start < 1) return null;
  const end = field.end.trim() === '' ? start : parsePosition(field.end);
  if (end === null || end < start) return null;
  return { start, end };
}

function labelOf(key: FieldKey): string {
  return FIELD_DEFINITIONS.find(item => item.key === key)?.label ?? key;
}

export function validateLayout(draft: LayoutDraft): string[] {
  const errors: string[] = [];
  const ranges: Array<{ key: FieldKey; start: number; end: number }> = [];
  for (const definition of FIELD_DEFINITIONS) {
    const field = draft[definition.key];
    const filled = field.start.trim() !== '' || field.end.trim() !== '';
    if (!filled) {
      if (definition.required) errors.push(`${definition.label} alanı için başlangıç zorunludur.`);
      continue;
    }
    const start = parsePosition(field.start);
    if (start === null || start < 1) {
      errors.push(`${definition.label}: başlangıç 1 veya daha büyük bir tam sayı olmalıdır.`);
      continue;
    }
    const end = field.end.trim() === '' ? start : parsePosition(field.end);
    if (end === null) {
      errors.push(`${definition.label}: bitiş bir tam sayı olmalıdır; tek sütun için boş bırakın.`);
      continue;
    }
    if (end < start) {
      errors.push(`${definition.label}: bitiş, başlangıçtan küçük olamaz.`);
      continue;
    }
    ranges.push({ key: definition.key, start, end });
  }
  for (let first = 0; first < ranges.length; first += 1) {
    for (let second = first + 1; second < ranges.length; second += 1) {
      const a = ranges[first];
      const b = ranges[second];
      if (a.start <= b.end && b.start <= a.end) errors.push(`${labelOf(a.key)} ile ${labelOf(b.key)} alanları çakışıyor.`);
    }
  }
  return errors;
}

function optionalRange(field: FieldDraft): BackendRange | null {
  const range = resolveRange(field);
  return range ? toBackendRange(range.start, range.end === range.start ? null : range.end) : null;
}

function requiredRange(field: FieldDraft): BackendRange {
  return optionalRange(field) ?? { start: 0, length: 1 };
}

interface RequestSettings { name: string; blankMarkChar: string; doubleMarkChar: string; encodingMode: OpticalEncodingMode; isDefault: boolean; }

export function requestFromDraft(draft: LayoutDraft, settings: RequestSettings): SaveOpticalTemplateRequest {
  const studentNumber = requiredRange(draft.studentNumber);
  const booklet = requiredRange(draft.bookletType);
  const answers = requiredRange(draft.answers);
  const name = optionalRange(draft.studentName);
  const examType = optionalRange(draft.examType);
  return {
    name: settings.name.trim(),
    studentNumberStart: studentNumber.start,
    studentNumberLength: studentNumber.length,
    studentNameStart: name?.start ?? null,
    studentNameLength: name?.length ?? null,
    bookletTypeStart: booklet.start,
    bookletTypeLength: booklet.length,
    examTypeStart: examType?.start ?? null,
    examTypeLength: examType?.length ?? null,
    answersStart: answers.start,
    answersLength: answers.length,
    blankMarkChar: settings.blankMarkChar,
    doubleMarkChar: settings.doubleMarkChar,
    encodingMode: settings.encodingMode,
    isDefault: settings.isDefault,
  };
}

export function buildPreview(draft: LayoutDraft, rawLine: string): LayoutPreview {
  const line = rawLine.replace(/[\r\n]/g, '');
  const resolved = FIELD_DEFINITIONS.map(definition => ({ key: definition.key, range: resolveRange(draft[definition.key]) }));
  const totalLength = resolved.reduce((max, item) => Math.max(max, item.range?.end ?? 0), 0);
  const cells: PreviewCell[] = [];
  for (let position = 1; position <= totalLength; position += 1) {
    const owner = resolved.find(item => item.range && position >= item.range.start && position <= item.range.end);
    cells.push({ char: line.charAt(position - 1), field: owner?.key ?? null, position });
  }
  const values: Record<FieldKey, string> = { studentNumber: '', examType: '', studentName: '', bookletType: '', answers: '' };
  for (const item of resolved) {
    if (item.range) values[item.key] = line.slice(item.range.start - 1, item.range.end);
  }
  const answerRange = resolveRange(draft.answers);
  const answerCount = answerRange ? answerRange.end - answerRange.start + 1 : 0;
  return { totalLength, answerCount, cells, values };
}
