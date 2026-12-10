/* Yapay zekâ önerilerinin eşleştirmeye uygulanmasını, kod çözümünü ve onay saklamasını sınar. */
import { afterEach, describe, expect, it } from 'vitest';
import type { LearningOutcome, OutcomeSuggestion } from '../../types/api';
import { acceptSuggestions, confidenceLabel, hasAiConsent, saveAiConsent, suggestionPairs } from './aiSuggestions';

const outcomes: LearningOutcome[] = [
  { id: 'o1', courseId: 'c1', description: 'Birinci', displayOrder: 1, updatedAt: '', code: 'D.Ö.Ç.1' },
  { id: 'o2', courseId: 'c1', description: 'İkinci', displayOrder: 2, updatedAt: '', code: 'D.Ö.Ç.2' },
];

const suggestion = (questionNumber: number, outcomeCodes: string[]): OutcomeSuggestion => ({ questionNumber, outcomeCodes, confidence: 0.8, reason: 'Uygun.' });

afterEach(() => window.localStorage.clear());

describe('aiSuggestions', () => {
  it('IP10_AcceptAddsQuestionToSuggestedOutcomeAndCountsAccepted', () => {
    const result = acceptSuggestions([], {}, outcomes, [suggestion(3, ['d.ö.ç.1'])]);
    expect(result.mappings).toEqual([{ learningOutcomeId: 'o1', questionNumbers: [3] }]);
    expect(result.accepted).toBe(1);
    expect(result.changed).toBe(0);
  });

  it('IP10_AcceptOverwritesExistingMappingAndCountsChanged', () => {
    const result = acceptSuggestions([{ learningOutcomeId: 'o1', questionNumbers: [2, 3] }], {}, outcomes, [suggestion(3, ['D.Ö.Ç.2'])]);
    expect(result.mappings.find(item => item.learningOutcomeId === 'o1')?.questionNumbers).toEqual([2]);
    expect(result.mappings.find(item => item.learningOutcomeId === 'o2')?.questionNumbers).toEqual([3]);
    expect(result.changed).toBe(1);
  });

  it('IP10_MultiOutcomeSuggestionGetsEqualSharesTotallingHundred', () => {
    const result = acceptSuggestions([], {}, outcomes, [suggestion(1, ['D.Ö.Ç.1', 'D.Ö.Ç.2'])]);
    expect(Number(result.shares['o1|1']) + Number(result.shares['o2|1'])).toBe(100);
  });

  it('IP10_SameMappingIsNotCountedAsChanged', () => {
    const result = acceptSuggestions([{ learningOutcomeId: 'o1', questionNumbers: [1] }], {}, outcomes, [suggestion(1, ['D.Ö.Ç.1'])]);
    expect(result.changed).toBe(0);
    expect(result.accepted).toBe(1);
  });

  it('IP10_UnknownCodesAreIgnoredAndInputIsNotMutated', () => {
    const original = [{ learningOutcomeId: 'o1', questionNumbers: [1] }];
    const result = acceptSuggestions(original, {}, outcomes, [suggestion(2, ['YOK'])]);
    expect(result.accepted).toBe(0);
    expect(original).toEqual([{ learningOutcomeId: 'o1', questionNumbers: [1] }]);
  });

  it('IP10_PairsMapOutcomeAndQuestionToSuggestion', () => {
    const pairs = suggestionPairs([suggestion(4, ['D.Ö.Ç.2'])], outcomes);
    expect(pairs.get('o2|4')?.reason).toBe('Uygun.');
    expect(pairs.has('o1|4')).toBe(false);
  });

  it('IP10_ConsentIsStoredPerUser', () => {
    expect(hasAiConsent('u1')).toBe(false);
    saveAiConsent('u1');
    expect(hasAiConsent('u1')).toBe(true);
    expect(hasAiConsent('u2')).toBe(false);
    expect(hasAiConsent(undefined)).toBe(false);
  });

  it('IP10_ConfidenceIsShownAsClampedPercent', () => {
    expect(confidenceLabel(0.856)).toBe('%86');
    expect(confidenceLabel(2)).toBe('%100');
    expect(confidenceLabel(-1)).toBe('%0');
  });
});
