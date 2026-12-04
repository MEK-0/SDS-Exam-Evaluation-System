// Katalog, öğrenme çıktısı ve Bologna denetim eylemlerinin Türkçe etiketini doğrular.
import { describe, expect, it } from 'vitest';
import { actionLabel, targetTypeLabel } from './auditLabels';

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
