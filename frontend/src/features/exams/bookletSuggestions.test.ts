// Kitapçık eşleme önerisindeki şık eşlemesinin çözümlenmesini, doğrulanmasını ve gösterim metinlerini doğrular.
import { describe, expect, it } from 'vitest';
import type { BookletMappingSuggestion } from '../../types/api';
import { confidenceText, describeChoiceMap, describeSources, formatChoiceMap, isPermutation, parseChoiceMap, questionLabel } from './bookletSuggestions';

const suggestion = (source: 'Text' | 'Ai'): BookletMappingSuggestion => ({
  bookletCode: 'B',
  referenceBookletCode: 'A',
  referenceQuestionNumber: 13,
  bookletQuestionNumber: 6,
  choiceMap: null,
  source,
  confidence: 0.876,
});

describe('bookletSuggestions', () => {
  it('M9_10_ParsesAndFormatsChoiceMap', () => {
    const draft = parseChoiceMap('A>C,B>A,C>E,D>B,E>D');
    expect(draft).toEqual({ A: 'C', B: 'A', C: 'E', D: 'B', E: 'D' });
    expect(formatChoiceMap(draft!)).toBe('A>C,B>A,C>E,D>B,E>D');
  });

  it('M9_10_RejectsChoiceMapThatIsNotAPermutation', () => {
    expect(parseChoiceMap('A>C,B>C,C>E,D>B,E>D')).toBeNull();
    expect(parseChoiceMap('A>C,B>A')).toBeNull();
    expect(parseChoiceMap(null)).toBeNull();
    expect(isPermutation({ A: 'A', B: 'B', C: 'C', D: 'D', E: 'E' })).toBe(true);
    expect(isPermutation({ A: 'A', B: 'A', C: 'C', D: 'D', E: 'E' })).toBe(false);
  });

  it('M9_10_DescribesChoiceMapForTheScreen', () => {
    expect(describeChoiceMap('B', 'A>C,B>A,C>E,D>B,E>D')).toBe('B: A→C, B→A, C→E, D→B, E→D');
    expect(describeChoiceMap('B', null)).toContain('aynı sırada');
  });

  it('M9_10_LabelsQuestionPairsAndSources', () => {
    expect(questionLabel(suggestion('Text'))).toBe('A 13 ↔ B 6');
    expect(describeSources([suggestion('Text'), suggestion('Text'), suggestion('Ai')])).toBe('3 öneri: 2 metinle, 1 yapay zekâ ile eşleşti.');
    expect(confidenceText(0.876)).toBe('%88');
  });
});
