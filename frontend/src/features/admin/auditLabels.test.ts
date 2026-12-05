// Katalog, öğrenme çıktısı ve Bologna denetim eylemlerinin Türkçe etiketini doğrular.
import { describe, expect, it } from 'vitest';
import { actionLabel, describeAuditValues, targetTypeLabel } from './auditLabels';

describe('auditLabels', () => {
  it('Y2_31_CatalogActionsHaveTurkishLabels', () => {
    ['LearningOutcomeAdded', 'OutcomeSetVersionChanged', 'BolognaImportApplied', 'CoordinatorLinked'].forEach(action => {
      expect(actionLabel(action)).not.toBe(action);
    });
  });
});

describe('auditLabels değerlendirme planı', () => {
  it('Y3_25_AssessmentPlanChangeHasTurkishLabels', () => {
    expect(actionLabel('AssessmentPlanChanged')).toBe('Değerlendirme planı değişti');
    expect(targetTypeLabel('CourseAssessmentPlanVersion')).toBe('Değerlendirme planı sürümü');
  });
});

describe('auditLabels dönem ve silinen notlar', () => {
  it('H22_RemovedGradesAreListedPerStudent', () => {
    expect(describeAuditValues('GradedStudentsRemoved', 'GradedStudents=2;2001=72.5;2002=-', null)).toEqual({
      text: '2 notlu öğrenci silindi',
      items: ['2001: 72,5', '2002: nihai not yok'],
    });
  });

  it('H18_RecalculationAndReplacedMatchAreReadable', () => {
    expect(actionLabel('TermResultsRecalculated')).toBe('Dönem sonuçları yeniden hesaplandı');
    expect(describeAuditValues('TermResultsRecalculated', null, 'ChangedStudents=3').text).toBe('3 öğrencinin dönem sonucu değişti');
    expect(describeAuditValues('StudentMatchManual', 'Replaced', null).text).toBe('Önceki eşleştirme değiştirildi');
  });
});
