// Katalog, öğrenme çıktısı ve Bologna denetim eylemlerinin Türkçe etiketini doğrular.
import { describe, expect, it } from 'vitest';
import { actionLabel } from './auditLabels';

describe('auditLabels', () => {
  it('Y2_31_CatalogActionsHaveTurkishLabels', () => {
    ['LearningOutcomeAdded', 'OutcomeSetVersionChanged', 'BolognaImportApplied', 'CoordinatorLinked'].forEach(action => {
      expect(actionLabel(action)).not.toBe(action);
    });
  });
});
