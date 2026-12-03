/* Optik alan dönüşümü, doğrulaması ve canlı önizleme hesabını doğrular. */
import { describe, expect, it } from 'vitest';
import { buildPreview, draftFromVersion, emptyDraft, fromBackendRange, requestFromDraft, SAMPLE_LINE, toBackendRange, validateLayout } from './opticalLayout';
import type { LayoutDraft } from './opticalLayout';
import type { OpticalTemplateVersion } from '../../types/api';

function standardDraft(): LayoutDraft {
  return {
    studentNumber: { start: '1', end: '9' },
    examType: { start: '10', end: '' },
    studentName: { start: '11', end: '40' },
    bookletType: { start: '41', end: '' },
    answers: { start: '42', end: '71' },
  };
}

const settings = { name: 'Form', blankMarkChar: ' ', doubleMarkChar: '*', encodingMode: 'Auto' as const, isDefault: false };

describe('opticalLayout', () => {
  it('K20_OneBasedRangeMapsToStartAndLength', () => {
    expect(toBackendRange(43, 67)).toEqual({ start: 42, length: 25 });
    expect(fromBackendRange(42, 25)).toEqual({ start: '43', end: '67' });
  });

  it('K20_SingleColumnFieldMapsToLengthOne', () => {
    expect(toBackendRange(10, null)).toEqual({ start: 9, length: 1 });
    expect(fromBackendRange(9, 1)).toEqual({ start: '10', end: '' });
  });

  it('K20_RequestCarriesZeroBasedOffsets', () => {
    const request = requestFromDraft({ ...standardDraft(), answers: { start: '43', end: '67' } }, settings);
    expect(request.answersStart).toBe(42);
    expect(request.answersLength).toBe(25);
    expect(request.studentNumberStart).toBe(0);
    expect(request.studentNumberLength).toBe(9);
    expect(request.bookletTypeLength).toBe(1);
    expect(request.studentNameStart).toBe(10);
  });

  it('K20_DraftFromVersionShowsOneBasedValues', () => {
    const version: OpticalTemplateVersion = {
      id: 'v', versionNo: 1, studentNumberStart: 0, studentNumberLength: 9, studentNameStart: 21, studentNameLength: 20,
      bookletTypeStart: 20, bookletTypeLength: 1, examTypeStart: 18, examTypeLength: 1, answersStart: 42, answersLength: 25,
      blankMarkChar: ' ', doubleMarkChar: '*', encodingMode: 'Auto', createdAt: '2026-01-01T00:00:00Z', createdByUserId: null, createdByName: '',
    };
    const draft = draftFromVersion(version);
    expect(draft.studentNumber).toEqual({ start: '1', end: '9' });
    expect(draft.answers).toEqual({ start: '43', end: '67' });
    expect(draft.bookletType).toEqual({ start: '21', end: '' });
    expect(validateLayout(draft)).toEqual([]);
  });

  it('R_FOTO_8_OverlappingFieldsReported', () => {
    const errors = validateLayout({ ...standardDraft(), studentName: { start: '11', end: '41' } });
    expect(errors).toContain('Ad Soyad ile Kitapçık alanları çakışıyor.');
  });

  it('R_FOTO_8_EndBeforeStartReported', () => {
    const errors = validateLayout({ ...standardDraft(), studentNumber: { start: '9', end: '3' } });
    expect(errors).toContain('Öğrenci No: bitiş, başlangıçtan küçük olamaz.');
  });

  it('R_FOTO_8_RequiredFieldsMissingReported', () => {
    expect(validateLayout(emptyDraft())).toHaveLength(3);
  });

  it('R_FOTO_7_PreviewSummaryMatchesStandardForm', () => {
    const preview = buildPreview(standardDraft(), SAMPLE_LINE);
    expect(SAMPLE_LINE).toHaveLength(71);
    expect(preview.totalLength).toBe(71);
    expect(preview.answerCount).toBe(30);
    expect(preview.values.studentNumber).toBe('211100011');
    expect(preview.values.bookletType).toBe('A');
  });

  it('R_FOTO_8_ShortPastedLineDoesNotThrowAndLeavesMissingPartBlank', () => {
    const preview = buildPreview(standardDraft(), '211100011F');
    expect(preview.cells).toHaveLength(71);
    expect(preview.values.studentNumber).toBe('211100011');
    expect(preview.values.answers).toBe('');
    expect(preview.cells[70].char).toBe('');
  });
});
