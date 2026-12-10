/* "Yapay Zekâ ile Öner" düğmesinin durumlarını, ilk kullanım onayını, öneri gösterimini ve kabul akışını sınar. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as api from '../../services/outcomeSuggestionApi';
import { authStore } from '../../services/authStore';
import { instructor } from '../../test/authUsers';
import type { LearningOutcome, LearningOutcomeQuestionMapping, OutcomeSuggestion, OutcomeSuggestionResult, OutcomeSuggestionStatus } from '../../types/api';
import { AiSuggestionPanel } from './AiSuggestionPanel';
import type { AcceptResult } from './aiSuggestions';

vi.mock('../../services/outcomeSuggestionApi', () => ({ getOutcomeSuggestionStatus: vi.fn(), requestOutcomeSuggestions: vi.fn(), reportAcceptedSuggestions: vi.fn() }));

const outcomes: LearningOutcome[] = [
  { id: 'o1', courseId: 'c1', description: 'Birinci çıktı', displayOrder: 1, updatedAt: '', code: 'D.Ö.Ç.1' },
  { id: 'o2', courseId: 'c1', description: 'İkinci çıktı', displayOrder: 2, updatedAt: '', code: 'D.Ö.Ç.2' },
];

const ready: OutcomeSuggestionStatus = { isConfigured: true, model: 'gemini-flash-latest', hasQuestionPaper: true, message: null };
const result: OutcomeSuggestionResult = {
  model: 'gemini-flash-latest',
  unmatchedQuestionCount: 3,
  warning: '3 soru eşleştirilemedi',
  suggestions: [
    { questionNumber: 2, outcomeCodes: ['D.Ö.Ç.2'], confidence: 0.55, reason: 'İkinci konuyu ölçer.' },
    { questionNumber: 1, outcomeCodes: ['D.Ö.Ç.1'], confidence: 0.9, reason: 'Birinci konuyu ölçer.' },
  ],
};

let accepted: AcceptResult[] = [];

function Harness({ locked = false, initial = [] }: { locked?: boolean; initial?: OutcomeSuggestion[] }) {
  const [suggestions, setSuggestions] = useState<OutcomeSuggestion[]>(initial);
  const mappings: LearningOutcomeQuestionMapping[] = [];
  return (
    <AiSuggestionPanel
      examId="e1"
      courseId="c1"
      examType="midterm"
      outcomes={outcomes}
      mappings={mappings}
      shares={{}}
      locked={locked}
      suggestions={suggestions}
      onSuggestionsChange={setSuggestions}
      onAccept={value => accepted.push(value)}
    />
  );
}

function renderPanel(props: { locked?: boolean; initial?: OutcomeSuggestion[] } = {}) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <MemoryRouter>
        <Harness {...props} />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

function allowConsent() {
  window.localStorage.setItem(`sds.aiConsent.${instructor().id}`, '1');
}

async function enabledButton() {
  await waitFor(() => expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' })).toBeEnabled());
  return screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' });
}

beforeEach(() => {
  vi.resetAllMocks();
  accepted = [];
  window.localStorage.clear();
  authStore.setSession('token', instructor());
  vi.mocked(api.getOutcomeSuggestionStatus).mockResolvedValue(ready);
  vi.mocked(api.requestOutcomeSuggestions).mockResolvedValue(result);
});

afterEach(() => authStore.clear());

describe('AiSuggestionPanel', () => {
  it('IP10_ButtonIsDisabledWithExplanationWhenAiIsNotConfigured', async () => {
    vi.mocked(api.getOutcomeSuggestionStatus).mockResolvedValue({ isConfigured: false, model: null, hasQuestionPaper: true, message: 'Yapay zekâ yapılandırılmamış. Eşleştirmeyi elle yapabilirsiniz.' });
    renderPanel();
    expect(await screen.findByText(/Yapay zekâ yapılandırılmamış/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' })).toBeDisabled();
  });

  it('IP10_ButtonIsDisabledWithUploadLinkWhenNoQuestionPaper', async () => {
    vi.mocked(api.getOutcomeSuggestionStatus).mockResolvedValue({ ...ready, hasQuestionPaper: false });
    renderPanel();
    const link = await screen.findByRole('link', { name: 'Önce sınav kağıdı yükleyin' });
    expect(link).toHaveAttribute('href', '/course/c1/exam/midterm/answer-key?examId=e1');
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' })).toBeDisabled();
  });

  it('IP10_InfoNoteIsAlwaysShown', async () => {
    renderPanel();
    expect(await screen.findByText(/Google Gemini.ye gönderilir. Öğrenci bilgisi gönderilmez/)).toBeInTheDocument();
  });

  it('IP10_FirstUseAsksConsentOnceAndStoresItPerUser', async () => {
    const user = userEvent.setup();
    renderPanel();
    await user.click(await enabledButton());
    expect(api.requestOutcomeSuggestions).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
    expect(api.requestOutcomeSuggestions).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' }));
    await user.click(screen.getByRole('button', { name: 'Onayla ve Öner' }));
    await waitFor(() => expect(api.requestOutcomeSuggestions).toHaveBeenCalledTimes(1));
    expect(window.localStorage.getItem(`sds.aiConsent.${instructor().id}`)).toBe('1');
    await user.click(await enabledButton());
    await waitFor(() => expect(api.requestOutcomeSuggestions).toHaveBeenCalledTimes(2));
    expect(screen.queryByRole('button', { name: 'Onayla ve Öner' })).not.toBeInTheDocument();
  });

  it('IP10_ButtonIsDisabledWhileRequestRunningAndDoubleClickCallsOnce', async () => {
    allowConsent();
    let resolve: (value: OutcomeSuggestionResult) => void = () => undefined;
    vi.mocked(api.requestOutcomeSuggestions).mockReturnValue(new Promise(done => { resolve = done; }));
    const user = userEvent.setup();
    renderPanel();
    await user.dblClick(await enabledButton());
    const busy = await screen.findByRole('button', { name: 'Öneriler hazırlanıyor...' });
    expect(busy).toBeDisabled();
    expect(api.requestOutcomeSuggestions).toHaveBeenCalledTimes(1);
    resolve(result);
    await screen.findByText('Soru 1');
  });

  it('IP10_ShowsSuggestionsSortedWithConfidenceReasonAndUnmatchedWarning', async () => {
    allowConsent();
    const user = userEvent.setup();
    renderPanel();
    await user.click(await enabledButton());
    const rows = await screen.findAllByRole('listitem');
    expect(within(rows[0]).getByText('Soru 1')).toBeInTheDocument();
    expect(within(rows[0]).getByText('D.Ö.Ç.1')).toHaveAttribute('title', 'Birinci çıktı');
    expect(within(rows[0]).getByText(/Güven %90/)).toBeInTheDocument();
    expect(within(rows[0]).getByText('Birinci konuyu ölçer.')).toBeInTheDocument();
    expect(rows[0]).toHaveAttribute('title', 'Birinci konuyu ölçer.');
    expect(screen.getByRole('status')).toHaveTextContent('3 soru eşleştirilemedi');
    expect(accepted).toHaveLength(0);
  });

  it('IP10_SingleAcceptAppliesOnlyThatSuggestion', async () => {
    const user = userEvent.setup();
    renderPanel({ initial: result.suggestions });
    await user.click(await screen.findByRole('button', { name: 'Soru 1 önerisini kabul et' }));
    expect(accepted).toHaveLength(1);
    expect(accepted[0].accepted).toBe(1);
    expect(accepted[0].mappings).toEqual([{ learningOutcomeId: 'o1', questionNumbers: [1] }]);
    expect(screen.queryByText('Soru 1')).not.toBeInTheDocument();
    expect(screen.getByText('Soru 2')).toBeInTheDocument();
  });

  it('IP10_RejectDropsOneSuggestionWithoutAccepting', async () => {
    const user = userEvent.setup();
    renderPanel({ initial: result.suggestions });
    await user.click(await screen.findByRole('button', { name: 'Soru 2 önerisini reddet' }));
    expect(accepted).toHaveLength(0);
    expect(screen.queryByText('Soru 2')).not.toBeInTheDocument();
    expect(screen.getByText('Soru 1')).toBeInTheDocument();
  });

  it('IP10_AcceptAllCountsAllSuggestions', async () => {
    const user = userEvent.setup();
    renderPanel({ initial: result.suggestions });
    await user.click(await screen.findByRole('button', { name: 'Tümünü kabul et' }));
    expect(accepted[0].accepted).toBe(2);
    expect(accepted[0].mappings).toHaveLength(2);
  });

  it('IP10_QuotaErrorMessageIsShownToTheUser', async () => {
    allowConsent();
    vi.mocked(api.requestOutcomeSuggestions).mockRejectedValue(new Error('Yapay zekâ kullanım kotası doldu. Bir süre sonra tekrar deneyin ya da eşleştirmeyi elle yapın.'));
    const user = userEvent.setup();
    renderPanel();
    await user.click(await enabledButton());
    expect(await screen.findByRole('alert')).toHaveTextContent('kotası doldu');
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' })).toBeEnabled();
  });

  it('IP10_LockedTermDisablesButton', async () => {
    renderPanel({ locked: true });
    await screen.findByText(/Google Gemini/);
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Öner' })).toBeDisabled();
  });
});
