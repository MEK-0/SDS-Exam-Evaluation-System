// Kitapçık eşleme önerilerinin önceden doldurulmuş gelmesini, yan yana soru metinlerini, düzeltmeyi, tek tek ve toplu onayı doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as api from '../../services/bookletSuggestionApi';
import type { LearningOutcomePage } from '../../types/api';
import { BookletSuggestionPanel } from './BookletSuggestionPanel';

vi.mock('../../services/bookletSuggestionApi', () => ({
  suggestBookletMappings: vi.fn(),
  approveBookletSuggestions: vi.fn(),
  rejectBookletSuggestions: vi.fn(),
}));

const longText = 'Önbellek vuruş oranı hangi değere en yakındır ve bu değer sistem başarımını nasıl etkiler?';

const page: LearningOutcomePage = {
  outcomes: [],
  bookletMappings: [{ referenceBookletCode: 'A', bookletCode: 'B', items: [{ referenceQuestionNumber: 1, bookletQuestionNumber: 1 }] }],
  questionMappings: [],
  questionCount: 3,
  isMultipleChoice: true,
  isComplete: false,
  opticalQuestionCount: 3,
  suggestions: [
    { bookletCode: 'B', referenceBookletCode: 'A', referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap: 'A>C,B>A,C>E,D>B,E>D', source: 'Text', confidence: 0.95 },
    { bookletCode: 'B', referenceBookletCode: 'A', referenceQuestionNumber: 2, bookletQuestionNumber: 3, choiceMap: null, source: 'Ai', confidence: 0.6 },
  ],
  questionTexts: [
    { bookletCode: 'A', questionNumber: 1, text: longText },
    { bookletCode: 'B', questionNumber: 2, text: longText },
  ],
  warnings: ['B kitapçığı 7. soru: cevap anahtarı ile şık eşlemesi uyuşmuyor.'],
};

function renderPanel(onApplied = vi.fn()) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <BookletSuggestionPanel examId="e1" page={page} onApplied={onApplied} />
    </QueryClientProvider>,
  );
  return onApplied;
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(api.approveBookletSuggestions).mockResolvedValue({ ...page, suggestions: [] });
  vi.mocked(api.rejectBookletSuggestions).mockResolvedValue({ ...page, suggestions: [] });
  vi.mocked(api.suggestBookletMappings).mockResolvedValue(page);
});

describe('BookletSuggestionPanel', () => {
  it('M9_12_ExplainsWhyThereAreNoSuggestions', () => {
    const client = new QueryClient();
    render(
      <QueryClientProvider client={client}>
        <BookletSuggestionPanel examId="e1" page={{ ...page, suggestions: [], suggestionNote: 'B kitapçığının sınav kâğıdı onaylanmamış.' }} onApplied={vi.fn()} />
      </QueryClientProvider>,
    );

    expect(screen.getByRole('note')).toHaveTextContent('B kitapçığının sınav kâğıdı onaylanmamış.');
  });

  it('M9_10_ShowsPrefilledSuggestionsWithSourceConfidenceAndChoiceMap', () => {
    renderPanel();

    expect(screen.getByText('A 1 ↔ B 2')).toBeInTheDocument();
    expect(screen.getByText('A 2 ↔ B 3')).toBeInTheDocument();
    expect(screen.getByText('B: A→C, B→A, C→E, D→B, E→D')).toBeInTheDocument();
    expect(screen.getByText('Metin')).toBeInTheDocument();
    expect(screen.getByText('Yapay zekâ')).toBeInTheDocument();
    expect(screen.getByText('Güven %95')).toBeInTheDocument();
    expect(screen.getByText(/2 öneri: 1 metinle, 1 yapay zekâ ile eşleşti/)).toBeInTheDocument();
    expect(screen.getByText(/Öneriler kaydedilmiş sayılmaz/)).toBeInTheDocument();
    expect(api.approveBookletSuggestions).not.toHaveBeenCalled();
  });

  it('M9_10_ShowsBothQuestionTextsSideBySideWhenBothPapersAreApproved', () => {
    renderPanel();

    const row = screen.getByText('A 1 ↔ B 2').closest('li') as HTMLElement;
    expect(within(row).getByText(/A 1:/).parentElement).toHaveTextContent(longText);
    expect(within(row).getByText(/B 2:/).parentElement).toHaveTextContent(longText);
    const second = screen.getByText('A 2 ↔ B 3').closest('li') as HTMLElement;
    expect(within(second).queryByText(/A 2:/)).not.toBeInTheDocument();
  });

  it('M9_10_ShowsKeyMismatchWarnings', () => {
    renderPanel();

    expect(screen.getByRole('list', { name: 'Şık eşleme uyarıları' })).toHaveTextContent('B kitapçığı 7. soru: cevap anahtarı ile şık eşlemesi uyuşmuyor.');
  });

  it('M9_10_ApprovesSingleSuggestionAndReportsResult', async () => {
    const onApplied = renderPanel();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'A 1 ↔ B 2 eşlemesini onayla' }));

    expect(api.approveBookletSuggestions).toHaveBeenCalledWith('e1', [{ bookletCode: 'B', referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap: 'A>C,B>A,C>E,D>B,E>D' }]);
    await vi.waitFor(() => expect(onApplied).toHaveBeenCalledWith({ ...page, suggestions: [] }));
  });

  it('M9_10_BulkApproveSendsAllSuggestionsAsProposed', async () => {
    renderPanel();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Tümünü Onayla' }));

    expect(api.approveBookletSuggestions).toHaveBeenCalledWith('e1', [
      { bookletCode: 'B', referenceQuestionNumber: 1, bookletQuestionNumber: 2, choiceMap: 'A>C,B>A,C>E,D>B,E>D' },
      { bookletCode: 'B', referenceQuestionNumber: 2, bookletQuestionNumber: 3, choiceMap: null },
    ]);
  });

  it('M9_10_TeacherCanCorrectQuestionAndChoiceMapBeforeApproving', async () => {
    renderPanel();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'A 2 ↔ B 3 eşlemesini düzelt' }));
    await user.selectOptions(screen.getByLabelText('A 2 ↔ B 3 kitapçık soru numarası'), '1');
    await user.click(screen.getByLabelText('Şık eşlemesi kullan'));
    await user.selectOptions(screen.getByLabelText('B A şıkkı referans şıkkı'), 'B');
    await user.selectOptions(screen.getByLabelText('B B şıkkı referans şıkkı'), 'A');
    await user.click(screen.getByRole('button', { name: 'A 2 ↔ B 1 eşlemesini onayla' }));

    expect(api.approveBookletSuggestions).toHaveBeenCalledWith('e1', [{ bookletCode: 'B', referenceQuestionNumber: 2, bookletQuestionNumber: 1, choiceMap: 'A>B,B>A,C>C,D>D,E>E' }]);
  });

  it('M9_10_BlocksApprovalWhenCorrectedChoiceMapIsNotAPermutation', async () => {
    renderPanel();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'A 2 ↔ B 3 eşlemesini düzelt' }));
    await user.click(screen.getByLabelText('Şık eşlemesi kullan'));
    await user.selectOptions(screen.getByLabelText('B A şıkkı referans şıkkı'), 'B');

    expect(screen.getByRole('alert')).toHaveTextContent('bire bir');
    expect(screen.getByRole('button', { name: 'A 2 ↔ B 3 eşlemesini onayla' })).toBeDisabled();
  });

  it('M9_10_RejectsOneSuggestionAndRegeneratesOnDemand', async () => {
    renderPanel();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'A 2 ↔ B 3 önerisini reddet' }));
    expect(api.rejectBookletSuggestions).toHaveBeenCalledWith('e1', 'B', [3]);

    await user.click(screen.getByRole('button', { name: 'Eşlemeyi Öner' }));
    expect(api.suggestBookletMappings).toHaveBeenCalledWith('e1');
  });

  it('M9_10_ShowsServerErrorWhenApprovalFails', async () => {
    vi.mocked(api.approveBookletSuggestions).mockRejectedValue(new Error('Şık eşlemesi A-E harflerinin tam ve bire bir bir permütasyonu olmalıdır.'));
    renderPanel();
    const user = userEvent.setup();

    await user.click(screen.getByRole('button', { name: 'Tümünü Onayla' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('permütasyonu');
  });
});
