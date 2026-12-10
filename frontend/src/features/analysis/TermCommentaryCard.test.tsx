/* "Dönem Değerlendirmesi ve İyileştirme Önerileri" kartının durumlarını, dondurulmuş dönem kilidini ve taslak-onay akışını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import * as api from '../../services/termCommentaryApi';
import { authStore } from '../../services/authStore';
import { instructor } from '../../test/authUsers';
import type { ExamCommentary, TermCommentaryState } from '../../types/api';
import { TermCommentaryCard } from './TermCommentaryCard';

vi.mock('../../services/termCommentaryApi', () => ({ getTermCommentary: vi.fn(), createTermCommentaryDraft: vi.fn(), saveTermCommentary: vi.fn() }));

const ready: TermCommentaryState = { canEdit: true, isFrozen: false, aiConfigured: true, aiModel: 'gemini-2.5-flash', aiMessage: null, saved: null };
const saved: ExamCommentary = {
  text: 'Dönem hedeflenen düzeyde geçti.',
  suggestions: [],
  source: 'Ai',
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
      <TermCommentaryCard courseId="c1" />
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  window.localStorage.clear();
  window.localStorage.setItem(`sds.aiConsent.${instructor().id}`, '1');
  authStore.setSession('token', instructor());
  vi.mocked(api.getTermCommentary).mockResolvedValue(ready);
});

afterEach(() => authStore.clear());

describe('TermCommentaryCard', () => {
  it('D6_ShowsTitleBothButtonsAndEmptyNote', async () => {
    renderCard();
    expect(await screen.findByText('Dönem Değerlendirmesi ve İyileştirme Önerileri')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' })).toBeEnabled();
    expect(screen.getByRole('button', { name: 'Kendim Yazacağım' })).toBeEnabled();
    expect(screen.getByText(/Henüz onaylanmış bir değerlendirme yok/)).toBeInTheDocument();
    expect(screen.getByText(/Öğrenci ve öğretim elemanı bilgisi gönderilmez/)).toBeInTheDocument();
  });

  it('D6_DraftIsEditableAndOnlySavedOnApprove', async () => {
    vi.mocked(api.createTermCommentaryDraft).mockResolvedValue({ draftId: 'd1', model: 'gemini-2.5-flash', text: 'Taslak metin.', suggestions: [] });
    vi.mocked(api.saveTermCommentary).mockResolvedValue({ ...saved, text: 'Taslak metin. Ek.' });
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    const box = await screen.findByLabelText('Değerlendirme metni');
    expect(box).toHaveValue('Taslak metin.');
    expect(screen.getByText(/yapay zekâ taslağıdır/)).toBeInTheDocument();
    expect(api.saveTermCommentary).not.toHaveBeenCalled();
    await user.type(box, ' Ek.');
    await user.click(screen.getByRole('button', { name: 'Onayla ve Kaydet' }));
    await waitFor(() => expect(api.saveTermCommentary).toHaveBeenCalledWith('c1', 'Taslak metin. Ek.', 'd1'));
  });

  it('D6_AiOffDisablesDraftButWithMessageAndManualWorks', async () => {
    vi.mocked(api.getTermCommentary).mockResolvedValue({ ...ready, aiConfigured: false, aiModel: null, aiMessage: 'Yapay zekâ yapılandırılmamış.' });
    vi.mocked(api.saveTermCommentary).mockResolvedValue({ ...saved, source: 'Manual', model: null, text: 'Elle yazdım.' });
    const user = userEvent.setup();
    renderCard();
    expect(await screen.findByText(/Yapay zekâ yapılandırılmamış/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Kendim Yazacağım' }));
    await user.type(screen.getByLabelText('Değerlendirme metni'), 'Elle yazdım.');
    await user.click(screen.getByRole('button', { name: 'Onayla ve Kaydet' }));
    await waitFor(() => expect(api.saveTermCommentary).toHaveBeenCalledWith('c1', 'Elle yazdım.', null));
  });

  it('D6_DraftErrorShowsMessageAndKeepsManualOption', async () => {
    vi.mocked(api.createTermCommentaryDraft).mockRejectedValue(new Error('Yapay zekâ servisi şu an yanıt vermiyor.'));
    const user = userEvent.setup();
    renderCard();
    await user.click(await screen.findByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Yapay zekâ servisi şu an yanıt vermiyor.');
    expect(screen.getByRole('button', { name: 'Kendim Yazacağım' })).toBeEnabled();
  });

  it('D6_FrozenTermShowsSavedTextReadOnly', async () => {
    vi.mocked(api.getTermCommentary).mockResolvedValue({ ...ready, isFrozen: true, saved });
    renderCard();
    expect(await screen.findByText('Dönem hedeflenen düzeyde geçti.')).toBeInTheDocument();
    expect(screen.getByText(/Yapay zekâ taslağı onaylandı \(model: gemini-2.5-flash\)/)).toBeInTheDocument();
    expect(screen.getByText(/Dönem kapalı ya da arşivlendiği için/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Yapay Zekâ ile Taslak Oluştur' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Düzenle' })).not.toBeInTheDocument();
  });

  it('D6_ReadOnlyUserSeesSavedTextWithoutButtons', async () => {
    vi.mocked(api.getTermCommentary).mockResolvedValue({ ...ready, canEdit: false, saved });
    renderCard();
    expect(await screen.findByText('Dönem hedeflenen düzeyde geçti.')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Kendim Yazacağım' })).not.toBeInTheDocument();
  });

  it('D6_ErrorStateOffersRetry', async () => {
    vi.mocked(api.getTermCommentary).mockRejectedValueOnce(new Error('Sunucu hatası.')).mockResolvedValue(ready);
    const user = userEvent.setup();
    renderCard();
    expect(await screen.findByRole('alert')).toHaveTextContent('Sunucu hatası.');
    await user.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByRole('button', { name: 'Kendim Yazacağım' })).toBeInTheDocument();
  });
});
