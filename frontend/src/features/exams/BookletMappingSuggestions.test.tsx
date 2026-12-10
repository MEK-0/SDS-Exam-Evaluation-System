/* Eşleştirme adımında kitapçık önerilerinin önceden dolu gelmesini, onay sonrası ızgaraya yansımasını ve şık eşlemesinin kaydedilmesini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as suggestionApi from '../../services/bookletSuggestionApi';
import * as examApi from '../../services/examApi';
import type { LearningOutcomePage as OutcomePage } from '../../types/api';
import { LearningOutcomePlaceholderPage } from './LearningOutcomePlaceholderPage';

vi.mock('../../services/examApi', () => ({
  getLearningOutcomePage: vi.fn(),
  createLearningOutcome: vi.fn(),
  saveBookletMappings: vi.fn(),
  saveOutcomeMappings: vi.fn(),
  completeExam: vi.fn(),
  applyReverseBookletMapping: vi.fn(),
  getCancellationSuggestions: vi.fn(),
}));
vi.mock('../../services/bookletSuggestionApi', () => ({
  suggestBookletMappings: vi.fn(),
  approveBookletSuggestions: vi.fn(),
  rejectBookletSuggestions: vi.fn(),
}));
vi.mock('../../services/outcomeSuggestionApi', () => ({
  getOutcomeSuggestionStatus: vi.fn().mockResolvedValue({ isConfigured: false, model: null, hasQuestionPaper: false, message: null }),
  requestOutcomeSuggestions: vi.fn(),
  reportAcceptedSuggestions: vi.fn(),
}));
vi.mock('../../services/catalogApi', () => ({ getCourseOutcomeSet: vi.fn(), changeCourseOutcomeSet: vi.fn() }));

const choiceMap = 'A>C,B>A,C>E,D>B,E>D';

function page(overrides: Partial<OutcomePage> = {}): OutcomePage {
  return {
    outcomes: [],
    bookletMappings: [{ referenceBookletCode: 'A', bookletCode: 'B', items: [1, 2, 3].map(number => ({ referenceQuestionNumber: number, bookletQuestionNumber: number })) }],
    questionMappings: [],
    questionCount: 3,
    isMultipleChoice: true,
    isComplete: false,
    opticalQuestionCount: 3,
    suggestions: [{ bookletCode: 'B', referenceBookletCode: 'A', referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap, source: 'Text', confidence: 0.97 }],
    questionTexts: [{ bookletCode: 'A', questionNumber: 1, text: 'Birinci kitapçık sorusu' }, { bookletCode: 'B', questionNumber: 2, text: 'İkinci kitapçık sorusu' }],
    warnings: [],
    ...overrides,
  };
}

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/final/learning-outcomes?examId=e1']}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/learning-outcomes" element={<LearningOutcomePlaceholderPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getLearningOutcomePage).mockResolvedValue(page());
  vi.mocked(examApi.getCancellationSuggestions).mockResolvedValue({ items: [], pendingCount: 0 });
});

describe('Kitapçık eşleme önerileri eşleştirme ekranında', () => {
  it('M9_10_SuggestionsArePrefilledAndNothingIsSavedAutomatically', async () => {
    renderPage();

    expect(await screen.findByText('A 1 ↔ B 2')).toBeInTheDocument();
    expect(screen.getByText('B: A→C, B→A, C→E, D→B, E→D')).toBeInTheDocument();
    expect(screen.getByText(/Birinci kitapçık sorusu/)).toBeInTheDocument();
    expect(screen.getByText(/İkinci kitapçık sorusu/)).toBeInTheDocument();
    expect(examApi.saveBookletMappings).not.toHaveBeenCalled();
    expect(suggestionApi.approveBookletSuggestions).not.toHaveBeenCalled();
    const grid = document.querySelectorAll('select');
    expect((grid[0] as HTMLSelectElement).value).toBe('1');
  });

  it('M9_10_ApprovedSuggestionUpdatesTheMappingGrid', async () => {
    const approved = page({
      bookletMappings: [{ referenceBookletCode: 'A', bookletCode: 'B', items: [{ referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap }, { referenceQuestionNumber: 2, bookletQuestionNumber: 1 }, { referenceQuestionNumber: 3, bookletQuestionNumber: 3 }] }],
      suggestions: [],
    });
    vi.mocked(suggestionApi.approveBookletSuggestions).mockResolvedValue(approved);
    vi.mocked(examApi.getLearningOutcomePage).mockResolvedValueOnce(page()).mockResolvedValue(approved);
    renderPage();
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'A 1 ↔ B 2 eşlemesini onayla' }));

    expect(suggestionApi.approveBookletSuggestions).toHaveBeenCalledWith('e1', [{ bookletCode: 'B', referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap }]);
    await waitFor(() => expect((document.querySelectorAll('select')[0] as HTMLSelectElement).value).toBe('2'));
    expect(screen.queryByText('A 1 ↔ B 2')).not.toBeInTheDocument();
  });

  it('M9_10_SavingTheGridKeepsTheChoiceMap', async () => {
    vi.mocked(examApi.getLearningOutcomePage).mockResolvedValue(page({
      suggestions: [],
      bookletMappings: [{ referenceBookletCode: 'A', bookletCode: 'B', items: [{ referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap }, { referenceQuestionNumber: 2, bookletQuestionNumber: 1 }, { referenceQuestionNumber: 3, bookletQuestionNumber: 3 }] }],
    }));
    vi.mocked(examApi.saveBookletMappings).mockResolvedValue(page());
    renderPage();
    const user = userEvent.setup();

    await user.click((await screen.findAllByRole('button', { name: 'Kaydet' }))[0]);

    const saved = vi.mocked(examApi.saveBookletMappings).mock.calls[0][1];
    expect(saved[0].items[0]).toEqual({ referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap });
  });

  it('M9_10_ShowsKeyMismatchWarningFromThePage', async () => {
    vi.mocked(examApi.getLearningOutcomePage).mockResolvedValue(page({ warnings: ['B kitapçığı 7. soru: cevap anahtarı ile şık eşlemesi uyuşmuyor.'] }));
    renderPage();

    expect(await screen.findByText('B kitapçığı 7. soru: cevap anahtarı ile şık eşlemesi uyuşmuyor.')).toBeInTheDocument();
  });

  it('M9_10_RegenerateButtonReplacesTheSuggestions', async () => {
    const regenerated = page({ suggestions: [{ bookletCode: 'B', referenceBookletCode: 'A', referenceQuestionNumber: 3, bookletQuestionNumber: 1, choiceMap: null, source: 'Ai', confidence: 0.5 }] });
    vi.mocked(suggestionApi.suggestBookletMappings).mockResolvedValue(regenerated);
    vi.mocked(examApi.getLearningOutcomePage).mockResolvedValueOnce(page()).mockResolvedValue(regenerated);
    renderPage();
    const user = userEvent.setup();

    await user.click(await screen.findByRole('button', { name: 'Eşlemeyi Öner' }));

    expect(await screen.findByText('A 3 ↔ B 1')).toBeInTheDocument();
  });
});
