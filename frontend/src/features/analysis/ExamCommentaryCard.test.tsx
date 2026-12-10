/* "Değerlendirme ve İyileştirme Önerileri" kartının durumlarını, taslak düzenlemeyi, ilk kullanım onayını ve onayla-kaydet akışını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as termLock from '../../hooks/useTermLock';
import * as api from '../../services/examCommentaryApi';
import { authStore } from '../../services/authStore';
import { instructor } from '../../test/authUsers';
import type { ExamCommentary, ExamCommentaryState } from '../../types/api';
import { ExamCommentaryCard } from './ExamCommentaryCard';

vi.mock('../../services/examCommentaryApi', () => ({ getExamCommentary: vi.fn(), createCommentaryDraft: vi.fn(), saveExamCommentary: vi.fn() }));
vi.mock('../../hooks/useTermLock', () => ({ useTermLock: vi.fn() }));

const ready: ExamCommentaryState = { examCompleted: true, canEdit: true, aiConfigured: true, aiModel: 'gemini-2.5-flash', aiMessage: null, saved: null };
const saved: ExamCommentary = {
  text: 'Sınav hedeflenen düzeyde geçti.',
  suggestions: [],
  source: 'AiEdited',
  model: 'gemini-2.5-flash',
  createdByName: 'Dr. Deneme',
  approvedByName: 'Dr. Deneme',
  createdAt: '2026-12-10T10:00:00Z',
  approvedAt: '2026-12-10T11:00:00Z',
};

function renderCard() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <ExamCommentaryCard examId="e1" courseId="c1" />
    </QueryClientProvider>,
  );
}

function allowConsent() {
  window.localStorage.setItem(`sds.aiConsent.${instructor().id}`, '1');
}

beforeEach(() => {
  vi.resetAllMocks();
  window.localStorage.clear();
  authStore.setSession('token', instructor());
  vi.mocked(termLock.useTermLock).mockReturnValue({ lock: 'open', isLoading: false, isLocked: false, canCorrect: () => true });
  vi.mocked(api.getExamCommentary).mockResolvedValue(ready);
});

afterEach(() => authStore.clear());

describe('ExamCommentaryCard', () => {
  it('B4_ShowsBothButtonsAndNoSavedTextInitially', async () => {
    renderCard();
    expect(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Kendim Yazacağım' })).toBeEnabled();
    expect(screen.getByText(/Henüz onaylanmış bir değerlendirme yok/)).toBeInTheDocument();
    expect(screen.getByText(/Google Gemini'ye gönderilir/)).toBeInTheDocument();
  });

  it('B4_AiOffDisablesDraftButtonWithMessageButManualWriteWorks', async () => {
    vi.mocked(api.getExamCommentary).mockResolvedValue({ ...ready, aiConfigured: false, aiModel: null, aiMessage: 'Yapay zekâ yapılandırılmamış.' });
    vi.mocked(api.saveExamCommentary).mockResolvedValue({ ...saved, source: 'Manual', model: null, text: 'Elle yazdım.' });
    const user = userEvent.setup();
    renderCard();
    expect(await screen.findByText(/Yapay zekâ yapılandırılmamış/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Kendim Yazacağım' }));
    await user.type(screen.getByLabelText('Değerlendirme metni'), 'Elle yazdım.');
    await user.click(screen.getByRole('button', { name: 'Onayla ve Kaydet' }));
    await waitFor(() => expect(api.saveExamCommentary).toHaveBeenCalledWith('e1', 'Elle yazdım.', null));
    expect(api.createCommentaryDraft).not.toHaveBeenCalled();
  });

  it('B4_FirstDraftAsksConsentOnceThenOpensEditableText', async () => {
    vi.mocked(api.createCommentaryDraft).mockResolvedValue({ draftId: 'd1', model: 'gemini-2.5-flash', text: 'Taslak metin.', suggestions: [] });
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    expect(api.createCommentaryDraft).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
    expect(api.createCommentaryDraft).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    await user.click(screen.getByRole('button', { name: 'Onayla ve Taslak Oluştur' }));
    expect(await screen.findByLabelText('Değerlendirme metni')).toHaveValue('Taslak metin.');
    expect(window.localStorage.getItem(`sds.aiConsent.${instructor().id}`)).toBe('1');
    expect(screen.getByText(/yapay zekâ taslağıdır/)).toBeInTheDocument();
    expect(api.saveExamCommentary).not.toHaveBeenCalled();
  });

  it('B4_ButtonIsDisabledWhileDraftRunsAndDoubleClickCallsOnce', async () => {
    allowConsent();
    let resolve: (value: Awaited<ReturnType<typeof api.createCommentaryDraft>>) => void = () => undefined;
    vi.mocked(api.createCommentaryDraft).mockReturnValue(new Promise(done => { resolve = done; }));
    const user = userEvent.setup();
    renderCard();
    await user.dblClick(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    expect(await screen.findByRole('button', { name: 'Taslak hazırlanıyor...' })).toBeDisabled();
    expect(api.createCommentaryDraft).toHaveBeenCalledTimes(1);
    resolve({ draftId: 'd1', model: 'm', text: 'Hazır.', suggestions: [] });
    expect(await screen.findByLabelText('Değerlendirme metni')).toHaveValue('Hazır.');
  });

  it('B4_EditedDraftIsSavedOnlyOnApprovalWithDraftId', async () => {
    allowConsent();
    vi.mocked(api.createCommentaryDraft).mockResolvedValue({ draftId: 'd1', model: 'm', text: 'Taslak.', suggestions: [] });
    vi.mocked(api.saveExamCommentary).mockResolvedValue(saved);
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    const field = await screen.findByLabelText('Değerlendirme metni');
    await user.type(field, ' Düzeltme.');
    expect(api.saveExamCommentary).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Onayla ve Kaydet' }));
    await waitFor(() => expect(api.saveExamCommentary).toHaveBeenCalledWith('e1', 'Taslak. Düzeltme.', 'd1'));
    await waitFor(() => expect(screen.queryByLabelText('Değerlendirme metni')).not.toBeInTheDocument());
  });

  it('B4_CancelDiscardsDraftWithoutSaving', async () => {
    allowConsent();
    vi.mocked(api.createCommentaryDraft).mockResolvedValue({ draftId: 'd1', model: 'm', text: 'Taslak.', suggestions: [] });
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    await screen.findByLabelText('Değerlendirme metni');
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));
    expect(screen.queryByLabelText('Değerlendirme metni')).not.toBeInTheDocument();
    expect(api.saveExamCommentary).not.toHaveBeenCalled();
    expect(screen.getByRole('button', { name: 'Kendim Yazacağım' })).toBeEnabled();
  });

  it('B4_DraftErrorMessageIsShownAndManualPathStaysAvailable', async () => {
    allowConsent();
    vi.mocked(api.createCommentaryDraft).mockRejectedValue(new Error('Yapay zekâ servisi şu an yoğun, biraz sonra tekrar deneyin.'));
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('servisi şu an yoğun');
    expect(screen.getByRole('alert')).toHaveTextContent('elle yazabilirsiniz');
    expect(screen.getByRole('button', { name: 'Kendim Yazacağım' })).toBeEnabled();
  });

  it('B4_SaveErrorIsShownInsideEditor', async () => {
    vi.mocked(api.saveExamCommentary).mockRejectedValue(new Error('Değerlendirme yalnızca tamamlanmış sınav için yazılabilir.'));
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Kendim Yazacağım' }));
    await user.type(screen.getByLabelText('Değerlendirme metni'), 'Metin');
    await user.click(screen.getByRole('button', { name: 'Onayla ve Kaydet' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('tamamlanmış sınav');
    expect(screen.getByLabelText('Değerlendirme metni')).toHaveValue('Metin');
  });

  it('B4_ApproveButtonIsDisabledForEmptyText', async () => {
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Kendim Yazacağım' }));
    expect(screen.getByRole('button', { name: 'Onayla ve Kaydet' })).toBeDisabled();
  });

  it('B4_SavedCommentaryShowsTextSourceAndApproverAndCanBeEdited', async () => {
    vi.mocked(api.getExamCommentary).mockResolvedValue({ ...ready, saved });
    const user = userEvent.setup();
    renderCard();
    expect(await screen.findByText('Sınav hedeflenen düzeyde geçti.')).toBeInTheDocument();
    expect(screen.getByText('Yapay zekâ taslağı düzenlendi (model: gemini-2.5-flash)')).toBeInTheDocument();
    expect(screen.getByText(/Onaylayan: Dr. Deneme/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Düzenle' }));
    expect(screen.getByLabelText('Değerlendirme metni')).toHaveValue('Sınav hedeflenen düzeyde geçti.');
  });

  it('B4_ReadOnlyUserSeesTextButNoButtons', async () => {
    vi.mocked(api.getExamCommentary).mockResolvedValue({ ...ready, canEdit: false, saved });
    renderCard();
    expect(await screen.findByText('Sınav hedeflenen düzeyde geçti.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kendim Yazacağım' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Düzenle' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' })).not.toBeInTheDocument();
  });

  it('B4_IncompleteExamShowsNoteAndNoButtons', async () => {
    vi.mocked(api.getExamCommentary).mockResolvedValue({ ...ready, examCompleted: false });
    renderCard();
    expect(await screen.findByText(/yalnızca tamamlanmış sınav için yazılabilir/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kendim Yazacağım' })).not.toBeInTheDocument();
  });

  it('B4_LockedTermBlocksWritingWithNotice', async () => {
    vi.mocked(termLock.useTermLock).mockReturnValue({ lock: 'closed', isLoading: false, isLocked: true, canCorrect: () => false });
    renderCard();
    expect(await screen.findByText(/Dönem kilitli olduğu için değerlendirme değiştirilemez/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kendim Yazacağım' })).not.toBeInTheDocument();
  });

  it('B4_LoadErrorShowsRetry', async () => {
    vi.mocked(api.getExamCommentary).mockRejectedValueOnce(new Error('Değerlendirme alınamadı.')).mockResolvedValue(ready);
    const user = userEvent.setup();
    renderCard();
    expect(await screen.findByRole('alert')).toHaveTextContent('Değerlendirme alınamadı.');
    await user.click(screen.getByRole('button', { name: /Tekrar Dene/ }));
    expect(await screen.findByRole('button', { name: 'Kendim Yazacağım' })).toBeInTheDocument();
  });
});
