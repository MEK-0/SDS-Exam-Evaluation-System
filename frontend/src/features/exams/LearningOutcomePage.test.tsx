/* Öğrenme çıktıları adımında ters sıra kısayolunu ve sınav tamamlama çakışma mesajını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as catalogApi from '../../services/catalogApi';
import * as examApi from '../../services/examApi';
import { authStore } from '../../services/authStore';
import * as suggestionApi from '../../services/outcomeSuggestionApi';
import { instructor } from '../../test/authUsers';
import type { CourseOutcomeSet, LearningOutcomePage as OutcomePage, OutcomeSetVersion } from '../../types/api';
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

vi.mock('../../services/outcomeSuggestionApi', () => ({
  getOutcomeSuggestionStatus: vi.fn().mockResolvedValue({ isConfigured: false, model: null, hasQuestionPaper: false, message: 'Yapay zekâ yapılandırılmamış.' }),
  requestOutcomeSuggestions: vi.fn(),
  reportAcceptedSuggestions: vi.fn(),
}));

vi.mock('../../services/catalogApi', () => ({ getCourseOutcomeSet: vi.fn(), changeCourseOutcomeSet: vi.fn() }));

const getPage = vi.mocked(examApi.getLearningOutcomePage);
const reverse = vi.mocked(examApi.applyReverseBookletMapping);
const complete = vi.mocked(examApi.completeExam);
const getSuggestions = vi.mocked(examApi.getCancellationSuggestions);

function page(items: number[]): OutcomePage {
  return {
    outcomes: [{ id: 'o1', courseId: 'c1', description: 'Çıktı 1', displayOrder: 1, updatedAt: '2026-01-01T00:00:00Z', code: 'D.Ö.Ç.1' }],
    bookletMappings: [
      {
        referenceBookletCode: 'A',
        bookletCode: 'B',
        items: items.map((value, index) => ({ referenceQuestionNumber: index + 1, bookletQuestionNumber: value })),
      },
    ],
    questionMappings: [{ learningOutcomeId: 'o1', questionNumbers: [1] }],
    questionCount: 3,
    isMultipleChoice: true,
    isComplete: false,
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
  getPage.mockResolvedValue(page([1, 2, 3]));
  getSuggestions.mockResolvedValue({ items: [], pendingCount: 0 });
});

describe('LearningOutcomePlaceholderPage', () => {
  it('K23_ReverseShortcutCallsEndpoint', async () => {
    const user = userEvent.setup();
    reverse.mockResolvedValue(page([3, 2, 1]));
    renderPage();
    await user.click(await screen.findByRole('button', { name: 'Ters sıra' }));
    await waitFor(() => expect(reverse).toHaveBeenCalledWith('e1', 'B'));
    await waitFor(() => {
      const selects = screen.getAllByRole('combobox');
      expect(selects[0]).toHaveValue('3');
      expect(selects[2]).toHaveValue('1');
    });
  });

  it('K26_CompleteConflictMessageShown', async () => {
    const user = userEvent.setup();
    const message = 'Bekleyen iptal önerileri var: B kitapçığı 2. soru.';
    complete.mockRejectedValue(new Error(message));
    renderPage();
    await user.click(await screen.findByRole('button', { name: 'Kaydet ve Analizi Gör' }));
    expect(await screen.findByText(message)).toBeInTheDocument();
  });
  it('IP10_AiSuggestionIsHighlightedAndNothingIsSavedUntilAccepted', async () => {
    const user = userEvent.setup();
    authStore.setSession('token', instructor());
    window.localStorage.setItem(`sds.aiConsent.${instructor().id}`, '1');
    vi.mocked(suggestionApi.getOutcomeSuggestionStatus).mockResolvedValue({ isConfigured: true, model: 'm', hasQuestionPaper: true, message: null });
    vi.mocked(suggestionApi.requestOutcomeSuggestions).mockResolvedValue({
      model: 'm',
      unmatchedQuestionCount: 0,
      warning: null,
      suggestions: [{ questionNumber: 2, outcomeCodes: ['D.Ö.Ç.1'], confidence: 0.7, reason: 'Konuya uygun.' }],
    });
    vi.mocked(suggestionApi.reportAcceptedSuggestions).mockResolvedValue(undefined);
    vi.mocked(examApi.saveOutcomeMappings).mockResolvedValue(page([1, 2, 3]));
    renderPage();
    const button = await screen.findByRole('button', { name: 'Yapay Zekâ ile Öner' });
    await waitFor(() => expect(button).toBeEnabled());
    await user.click(button);
    await screen.findByText('Soru 2');
    const cell = screen.getByLabelText('Çıktı 1 soru 2').closest('td');
    expect(cell).toHaveAttribute('data-suggested', 'true');
    expect(cell).toHaveAttribute('title', expect.stringContaining('Konuya uygun.'));
    expect(screen.getByLabelText('Çıktı 1 soru 2')).not.toBeChecked();
    expect(examApi.saveOutcomeMappings).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Soru 2 önerisini kabul et' }));
    expect(screen.getByLabelText('Çıktı 1 soru 2')).toBeChecked();
    await waitFor(() => expect(examApi.saveOutcomeMappings).toHaveBeenCalledWith('e1', [{ learningOutcomeId: 'o1', questionNumbers: [1, 2] }]));
    await waitFor(() => expect(suggestionApi.reportAcceptedSuggestions).toHaveBeenCalledWith('e1', 1, 0));
    authStore.clear();
    window.localStorage.clear();
  });

  it('IP10_ManualMappingWorksWhenAiIsNotConfigured', async () => {
    vi.mocked(suggestionApi.getOutcomeSuggestionStatus).mockResolvedValue({ isConfigured: false, model: null, hasQuestionPaper: false, message: 'Yapay zekâ yapılandırılmamış.' });
    renderPage();
    expect(await screen.findByRole('button', { name: 'Yapay Zekâ ile Öner' })).toBeDisabled();
    await userEvent.setup().click(screen.getByLabelText('Çıktı 1 soru 3'));
    expect(screen.getByLabelText('Çıktı 1 soru 3')).toBeChecked();
    expect(screen.getByRole('button', { name: 'Kaydet ve Analizi Gör' })).toBeEnabled();
  });

  it('K26_CompleteDisabledWhilePendingSuggestions', async () => {
    getSuggestions.mockResolvedValue({ items: [], pendingCount: 2 });
    renderPage();
    const button = await screen.findByRole('button', { name: 'Kaydet ve Analizi Gör' });
    expect(await screen.findByText(/2 bekleyen iptal önerisi var/)).toBeInTheDocument();
    expect(button).toBeDisabled();
  });
});

function version(id: string, versionNo: number, description: string): OutcomeSetVersion {
  return {
    id,
    versionNo,
    source: 'Live',
    createdAt: '2026-12-01T00:00:00Z',
    outcomes: [{ id: `${id}-o`, code: 'D.Ö.Ç.1', description, displayOrder: 1 }],
  };
}

function outcomeSet(overrides: Partial<CourseOutcomeSet> = {}): CourseOutcomeSet {
  return {
    courseId: 'c1',
    catalogCourseId: 'cc1',
    boundVersion: version('v1', 1, 'Eski çıktı'),
    currentVersion: version('v2', 2, 'Katalogdaki yeni çıktı'),
    canChange: true,
    blockedReason: null,
    draftMappingCount: 3,
    ...overrides,
  };
}

function replacedPage(): OutcomePage {
  const base = page([1, 2, 3]);
  return {
    ...base,
    outcomes: [{ ...base.outcomes[0], id: 'n1' }, { ...base.outcomes[0], id: 'n2', description: 'Çıktı 2', code: 'D.Ö.Ç.2' }],
    questionMappings: [{ learningOutcomeId: 'n1', questionNumbers: [1] }],
  };
}

describe('LearningOutcomePlaceholderPage outcome versions', () => {
  it('KK3_Y6_8_ManualAddRebuildsMappingsWithNewOutcomeIds', async () => {
    const user = userEvent.setup();
    vi.mocked(examApi.createLearningOutcome).mockImplementation(async () => {
      getPage.mockResolvedValue(replacedPage());
      return replacedPage().outcomes[1];
    });
    vi.mocked(examApi.saveOutcomeMappings).mockResolvedValue(replacedPage());
    renderPage();
    await user.type(await screen.findByLabelText('Çıktı Açıklaması'), 'Çıktı 2');
    await user.click(screen.getByRole('button', { name: 'Öğrenme Çıktısı Ekle' }));
    await user.click(await screen.findByRole('checkbox', { name: 'Çıktı 2 soru 2' }));
    await user.click(screen.getAllByRole('button', { name: 'Kaydet' })[1]);
    await waitFor(() => expect(examApi.saveOutcomeMappings).toHaveBeenCalledWith('e1', [
      { learningOutcomeId: 'n1', questionNumbers: [1] },
      { learningOutcomeId: 'n2', questionNumbers: [2] },
    ]));
  });

  it('R15_2_FetchShowsCatalogVersionWithoutChangingBinding', async () => {
    const user = userEvent.setup();
    vi.mocked(catalogApi.getCourseOutcomeSet).mockResolvedValue(outcomeSet());
    renderPage();
    await user.click(await screen.findByRole('button', { name: 'Öğrenme Çıktılarını Getir' }));
    expect(await screen.findByText(/Katalogdaki yeni çıktı/)).toBeInTheDocument();
    expect(catalogApi.getCourseOutcomeSet).toHaveBeenCalledWith('c1');
    expect(catalogApi.changeCourseOutcomeSet).not.toHaveBeenCalled();
  });

  it('KK3_Y6_8_VersionChangeNeedsConfirmationAndReportsRemovedMappings', async () => {
    const user = userEvent.setup();
    vi.mocked(catalogApi.getCourseOutcomeSet).mockResolvedValue(outcomeSet());
    vi.mocked(catalogApi.changeCourseOutcomeSet).mockImplementation(async () => {
      getPage.mockResolvedValue(replacedPage());
      const next = outcomeSet({ boundVersion: version('v2', 2, 'Katalogdaki yeni çıktı'), canChange: false });
      vi.mocked(catalogApi.getCourseOutcomeSet).mockResolvedValue(next);
      return { outcomeSet: next, removedMappingCount: 3, affectedExams: [{ examId: 'e1', examType: 'Final', removedMappingCount: 3 }] };
    });
    renderPage();
    await user.click(await screen.findByRole('button', { name: 'Öğrenme Çıktılarını Getir' }));
    await user.click(await screen.findByRole('button', { name: 'Yeni Sürüme Geç' }));
    expect(screen.getByText(/3 soru ilişkisi silinecek/)).toBeInTheDocument();
    expect(catalogApi.changeCourseOutcomeSet).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Onayla' }));
    await waitFor(() => expect(catalogApi.changeCourseOutcomeSet).toHaveBeenCalledWith('c1', 'v2'));
    expect(await screen.findByText(/3 soru ilişkisi silindi \(Final: 3\)/)).toBeInTheDocument();
    expect(await screen.findByRole('checkbox', { name: 'Çıktı 2 soru 1' })).not.toBeChecked();
    expect(screen.getByRole('checkbox', { name: 'Çıktı 1 soru 1' })).toBeChecked();
  });

  it('KK3_Y6_8_BlockedVersionChangeShowsReason', async () => {
    const user = userEvent.setup();
    const reason = 'Tamamlanmış sınavı olan dersin öğrenme çıktısı sürümü değiştirilemez.';
    vi.mocked(catalogApi.getCourseOutcomeSet).mockResolvedValue(outcomeSet({ canChange: false, blockedReason: reason }));
    renderPage();
    await user.click(await screen.findByRole('button', { name: 'Öğrenme Çıktılarını Getir' }));
    expect(await screen.findByText(reason)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yeni Sürüme Geç' })).not.toBeInTheDocument();
  });
});

function sharedPage(): OutcomePage {
  const base = page([1, 2, 3]);
  const outcome = base.outcomes[0];
  return {
    ...base,
    outcomes: [outcome, { ...outcome, id: 'o2', description: 'Çıktı 2', code: 'D.Ö.Ç.2' }, { ...outcome, id: 'o3', description: 'Çıktı 3', code: 'D.Ö.Ç.3' }],
    questionMappings: [{ learningOutcomeId: 'o1', questionNumbers: [1], shares: [{ questionNumber: 1, sharePercent: 100 }] }],
  };
}

describe('LearningOutcomePlaceholderPage puan payları', () => {
  it('Y4_1_SharesMustTotalHundredBeforeSaveAndCompletion', async () => {
    const user = userEvent.setup();
    getPage.mockResolvedValue(sharedPage());
    vi.mocked(examApi.saveOutcomeMappings).mockResolvedValue(sharedPage());
    renderPage();
    await user.click(await screen.findByRole('checkbox', { name: 'Çıktı 2 soru 1' }));
    const complete = screen.getByRole('button', { name: 'Kaydet ve Analizi Gör' });
    const save = screen.getAllByRole('button', { name: 'Kaydet' })[1];
    expect(complete).toBeDisabled();
    expect(save).toBeDisabled();
    await user.type(screen.getByRole('textbox', { name: 'Çıktı 1 soru 1 puan payı' }), '70');
    await user.type(screen.getByRole('textbox', { name: 'Çıktı 2 soru 1 puan payı' }), '20');
    expect(screen.getByTestId('share-total-1')).toHaveTextContent('90');
    expect(screen.getByRole('alert')).toHaveTextContent('Puan paylarının toplamı 100 olmayan sorular: 1.');
    expect(complete).toBeDisabled();
    await user.clear(screen.getByRole('textbox', { name: 'Çıktı 2 soru 1 puan payı' }));
    await user.type(screen.getByRole('textbox', { name: 'Çıktı 2 soru 1 puan payı' }), '30');
    expect(screen.getByTestId('share-total-1')).toHaveTextContent('100');
    expect(complete).toBeEnabled();
    await user.click(save);
    await waitFor(() => expect(examApi.saveOutcomeMappings).toHaveBeenCalledWith('e1', [
      { learningOutcomeId: 'o1', questionNumbers: [1], shares: [{ questionNumber: 1, sharePercent: 70 }] },
      { learningOutcomeId: 'o2', questionNumbers: [1], shares: [{ questionNumber: 1, sharePercent: 30 }] },
    ]));
  });

  it('Y4_1_EqualSplitShortcutGivesRemainderToFirstOutcome', async () => {
    const user = userEvent.setup();
    getPage.mockResolvedValue(sharedPage());
    complete.mockResolvedValue(sharedPage());
    renderPage();
    await user.click(await screen.findByRole('checkbox', { name: 'Çıktı 3 soru 1' }));
    await user.click(screen.getByRole('checkbox', { name: 'Çıktı 2 soru 1' }));
    await user.click(screen.getByRole('button', { name: 'Soru 1 paylarını eşit dağıt' }));
    expect(screen.getByRole('textbox', { name: 'Çıktı 1 soru 1 puan payı' })).toHaveValue('33.34');
    expect(screen.getByRole('textbox', { name: 'Çıktı 2 soru 1 puan payı' })).toHaveValue('33.33');
    expect(screen.getByRole('textbox', { name: 'Çıktı 3 soru 1 puan payı' })).toHaveValue('33.33');
    expect(screen.getByTestId('share-total-1')).toHaveTextContent('100');
    await user.click(screen.getByRole('button', { name: 'Kaydet ve Analizi Gör' }));
    await waitFor(() => expect(complete).toHaveBeenCalled());
    const sent = complete.mock.calls[0][2];
    expect(sent.flatMap(item => item.shares ?? []).map(item => item.sharePercent).sort()).toEqual([33.33, 33.33, 33.34]);
  });
});
