// Soru bankasının listeleme, süzme, sayfalama ve durum davranışlarını sınar.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as questionBankApi from '../../services/questionBankApi';
import type { QuestionBankItem, QuestionBankResponse } from '../../types/api';
import { QuestionBankPage } from './QuestionBankPage';

vi.mock('../../services/questionBankApi', () => ({ getQuestionBank: vi.fn() }));

const item: QuestionBankItem = {
  questionId: 'q1', catalogCourseId: 'cc1', courseCode: 'BLM101', courseName: 'Programlama', courseId: 'c1', examId: 'e1',
  academicYear: '2025-2026', season: 'Fall', termName: '2025-2026 Güz', examType: 'Midterm', examDate: null, questionNumber: 3,
  text: 'Yığın nedir?', hasText: true, options: [{ label: 'A', text: 'Veri yapısı' }], points: 5,
  outcomes: [{ outcomeId: 'o1', code: 'ÖÇ1', description: 'Veri yapılarını bilir', versionNo: 1, sharePercent: 100 }],
  participatingCount: 12, successRate: 75, correctRate: 66.666, difficulty: 0.67, difficultyLevel: 2, discrimination: null,
  discriminationNote: 'Katılım yetersiz', isCancelled: false, cancelledBooklets: [],
  history: [
    {
      questionId: 'q0', courseId: 'c0', examId: 'e0', termName: '2024-2025 Güz', examType: 'Final', examDate: null,
      questionNumber: 7, correctRate: 40, difficulty: 0.4, difficultyLevel: 3, discrimination: 0.25, isCancelled: true,
    },
  ],
};

const response: QuestionBankResponse = {
  items: [item, { ...item, questionId: 'q2', questionNumber: 4, text: null, hasText: false, options: [], history: [] }],
  totalCount: 45,
  page: 1,
  pageSize: 20,
  courses: [{ catalogCourseId: 'cc1', code: 'BLM101', name: 'Programlama' }],
  outcomes: [{ outcomeId: 'o1', catalogCourseId: 'cc1', code: 'ÖÇ1', description: 'Veri yapılarını bilir', versionNo: 1 }],
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={client}>
      <QuestionBankPage />
    </QueryClientProvider>,
  );
}

function lastFilters() {
  return vi.mocked(questionBankApi.getQuestionBank).mock.lastCall?.[0];
}

beforeEach(() => {
  vi.resetAllMocks();
});

describe('QuestionBankPage', () => {
  it('Y5_36_ListsQuestionWithStatisticsOutcomesAndHistory', async () => {
    vi.mocked(questionBankApi.getQuestionBank).mockResolvedValue(response);
    renderPage();
    const card = await screen.findByRole('article', { name: 'BLM101 soru 3' });
    expect(within(card).getByText('Yığın nedir?')).toBeInTheDocument();
    expect(within(card).getByText('%66,67')).toBeInTheDocument();
    expect(within(card).getByText('0,67')).toBeInTheDocument();
    expect(within(card).getByText('Katılım yetersiz')).toBeInTheDocument();
    expect(within(card).getByText('Veri yapılarını bilir', { exact: false })).toBeInTheDocument();
    expect(within(card).getByText('Kullanım geçmişi (1)')).toBeInTheDocument();
    expect(within(card).getByText('2024-2025 Güz')).toBeInTheDocument();
    const withoutText = screen.getByRole('article', { name: 'BLM101 soru 4' });
    expect(within(withoutText).getByText('Metin yok')).toBeInTheDocument();
  });

  it('Y5_36_FiltersAndPagingAreSentToServer', async () => {
    const user = userEvent.setup();
    vi.mocked(questionBankApi.getQuestionBank).mockImplementation(async filters => ({ ...response, page: filters.page }));
    renderPage();
    await screen.findByText('Sayfa 1 / 3');
    await user.click(screen.getByRole('button', { name: 'Sonraki' }));
    await screen.findByText('Sayfa 2 / 3');
    expect(lastFilters()).toMatchObject({ page: 2 });
    await user.type(screen.getByLabelText('Soru metninde ara'), ' yığın ');
    await user.click(screen.getByRole('button', { name: 'Ara' }));
    await waitFor(() => expect(lastFilters()).toMatchObject({ search: 'yığın', page: 1 }));
    await screen.findByText('Toplam 45 soru');
    await user.selectOptions(screen.getByLabelText('Ders'), 'cc1');
    await waitFor(() => expect(lastFilters()).toMatchObject({ catalogCourseId: 'cc1' }));
    await screen.findByText('Toplam 45 soru');
    await user.selectOptions(screen.getByLabelText('Öğrenme çıktısı'), 'o1');
    await user.selectOptions(screen.getByLabelText('Güçlük derecesi'), '2');
    await waitFor(() => expect(lastFilters()).toMatchObject({ outcomeId: 'o1', difficultyLevel: 2 }));
  });

  it('Y5_37_EmptyResultShowsEmptyState', async () => {
    vi.mocked(questionBankApi.getQuestionBank).mockResolvedValue({ ...response, items: [], totalCount: 0, courses: [], outcomes: [] });
    renderPage();
    expect(await screen.findByText('Yetkili olduğunuz derslerde tamamlanmış sınav sorusu yok.')).toBeInTheDocument();
  });

  it('Y5_36_ErrorShowsRetry', async () => {
    const user = userEvent.setup();
    vi.mocked(questionBankApi.getQuestionBank).mockRejectedValueOnce(new Error('Sunucu hatası.')).mockResolvedValue(response);
    renderPage();
    expect(await screen.findByRole('alert')).toHaveTextContent('Sunucu hatası.');
    await user.click(screen.getByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByRole('article', { name: 'BLM101 soru 3' })).toBeInTheDocument();
  });
});
