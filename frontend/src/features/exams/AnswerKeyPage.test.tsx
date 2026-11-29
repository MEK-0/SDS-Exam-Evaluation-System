/* AnswerKeyPage için kitapçık sıra numaralandırması ve düzenlenebilir maksimum puan davranışlarını doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import type { AnswerKey, AnswerKeyBooklet } from '../../types/api';
import { AnswerKeyPage } from './AnswerKeyPage';

vi.mock('../../services/examApi', () => ({
  getAnswerKey: vi.fn(),
  getOpticalRecords: vi.fn(),
  updateAnswerKey: vi.fn(),
  decideCancellationSuggestion: vi.fn(),
}));

const getAnswerKey = vi.mocked(examApi.getAnswerKey);
const getOpticalRecords = vi.mocked(examApi.getOpticalRecords);
const updateAnswerKey = vi.mocked(examApi.updateAnswerKey);
const decideCancellationSuggestion = vi.mocked(examApi.decideCancellationSuggestion);

function booklet(code: string): AnswerKeyBooklet {
  return {
    id: `b-${code}`,
    bookletCode: code,
    questionCount: 4,
    questions: [1, 2, 3, 4].map(number => ({
      id: `${code}${number}`,
      examQuestionId: `q${number}`,
      examQuestionNumber: number,
      displayQuestionNumber: number,
      acceptedAnswers: ['A'],
      points: 25,
      status: 'Active',
      cancellationPolicy: 'AwardFullPoints',
    })),
  };
}

const answerKey: AnswerKey = {
  id: 'k1',
  examId: 'e1',
  maximumScore: 100,
  questionCount: 4,
  dynamicScoring: true,
  allowMultipleAnswers: false,
  cancelledQuestionPolicy: 'ExcludeFromTotal',
  status: 'Draft',
  updatedAt: '2026-01-01T00:00:00Z',
  isComplete: false,
  questions: [],
  booklets: [booklet('A'), booklet('B')],
  validationIssues: [],
  cancellationSuggestions: [],
  pendingCancellationSuggestionCount: 0,
  droppedOutcomeLinkCount: 0,
};

function renderPage() {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/final/answer-key?examId=e1']}>
        <Routes>
          <Route path="/course/:courseId/exam/:examType/answer-key" element={<AnswerKeyPage />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  getAnswerKey.mockResolvedValue(answerKey);
  getOpticalRecords.mockResolvedValue([]);
  updateAnswerKey.mockResolvedValue(answerKey);
});

describe('AnswerKeyPage', () => {
  it('KK4_H15_BookletBNotReversedByDefault', async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Kitapçık B');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updateAnswerKey).toHaveBeenCalled());
    const input = updateAnswerKey.mock.calls[0][1];
    const bookletB = input.booklets.find(item => item.bookletCode === 'B');
    expect(bookletB?.questions.map(item => item.examQuestionNumber)).toEqual([1, 2, 3, 4]);
    expect(bookletB?.questions.every(item => item.examQuestionNumber === item.displayQuestionNumber)).toBe(true);
  });

  it('R12_1_MaximumScoreIsEditableAndSaved', async () => {
    const user = userEvent.setup();
    renderPage();
    const field = await screen.findByLabelText('Maksimum Puan');
    expect(field).not.toHaveAttribute('readonly');
    await user.clear(field);
    await user.type(field, '120');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updateAnswerKey).toHaveBeenCalled());
    const input = updateAnswerKey.mock.calls[0][1];
    expect(input.maximumScore).toBe(120);
    expect(input.questions.every(item => item.points === 30)).toBe(true);
  });

  it('R12_1_NonPositiveMaximumScoreIsRejected', async () => {
    const user = userEvent.setup();
    renderPage();
    const field = await screen.findByLabelText('Maksimum Puan');
    await user.clear(field);
    await user.type(field, '0');
    expect(screen.getByText('Maksimum puan sıfırdan büyük bir sayı olmalıdır.')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    expect(updateAnswerKey).not.toHaveBeenCalled();
  });

  it('KK5_H10_DroppedOutcomeLinksWarningShown', async () => {
    const user = userEvent.setup();
    updateAnswerKey.mockResolvedValue({ ...answerKey, droppedOutcomeLinkCount: 2 });
    renderPage();
    await screen.findByText('Kitapçık B');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    const alert = await screen.findByRole('alert');
    expect(alert.textContent).toContain('2 öğrenme çıktısı eşleştirmesi kaldırıldı');
  });

  it('KK5_H10_NoWarningWhenNoLinksDropped', async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Kitapçık B');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await screen.findByText('Cevap anahtarı kaydedildi.');
    expect(screen.queryByRole('alert')).toBeNull();
  });
  it('R12_3_SaveDisabledWhenManualPointsDoNotSumToMax', async () => {
    const user = userEvent.setup();
    renderPage();
    await user.click(await screen.findByLabelText('Puanları Dinamik Dağıt'));
    const save = screen.getByRole('button', { name: 'Kaydet' });
    expect(save).toBeEnabled();
    const field = screen.getByLabelText('Kitapçık A soru 1 puanı');
    await user.clear(field);
    await user.type(field, '30');
    expect(save).toBeDisabled();
    expect(screen.getByText(/Soru puanlarının toplamı \(105\) maksimum puana \(100\) eşit olmalıdır/)).toBeInTheDocument();
    await user.clear(field);
    await user.type(field, '25');
    expect(save).toBeEnabled();
    await user.click(save);
    await waitFor(() => expect(updateAnswerKey).toHaveBeenCalled());
    expect(updateAnswerKey.mock.calls[0][1].dynamicScoring).toBe(false);
  });

  it('R12_5_ManualEntryHidesOpticalSelect', async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Kitapçık B');
    expect(screen.getAllByLabelText('Optikten seç')).toHaveLength(2);
    await user.click(screen.getAllByLabelText('Optik dosyası kullanmadan manuel giriş yap')[0]);
    expect(screen.getAllByLabelText('Optikten seç')).toHaveLength(1);
  });

  it('K9_CancelQuestionSendsStatusAndPolicy', async () => {
    const user = userEvent.setup();
    renderPage();
    await screen.findByText('Kitapçık B');
    await user.click(screen.getByRole('button', { name: 'Kitapçık A soru 1 iptal et' }));
    await user.selectOptions(screen.getByRole('combobox', { name: /İptal politikası/ }), 'DeductAndScale');
    await user.click(screen.getAllByRole('button', { name: 'B' })[0]);
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(updateAnswerKey).toHaveBeenCalled());
    const input = updateAnswerKey.mock.calls[0][1];
    const cancelled = input.booklets[0].questions[0];
    expect(cancelled.status).toBe('Cancelled');
    expect(cancelled.cancellationPolicy).toBe('DeductAndScale');
    expect(cancelled.acceptedAnswers).toEqual(['A', 'B']);
    expect(input.booklets[0].questions[1].status).toBe('Active');
    expect(input.booklets[0].questions[1].cancellationPolicy).toBe('AwardFullPoints');
  });

  it('K26_ApproveAndRejectCallEndpoints', async () => {
    const user = userEvent.setup();
    const suggestion = (id: string, target: number) => ({
      id,
      sourceBookletCode: 'A',
      sourceQuestionNumber: 1,
      targetBookletCode: 'B',
      targetQuestionNumber: target,
      policy: 'AwardFullPoints' as const,
      status: 'Pending' as const,
      createdAt: '2026-01-01T00:00:00Z',
      decidedAt: null,
    });
    getAnswerKey.mockResolvedValue({ ...answerKey, cancellationSuggestions: [suggestion('s1', 1), suggestion('s2', 2)], pendingCancellationSuggestionCount: 2 });
    decideCancellationSuggestion.mockResolvedValue({ items: [], pendingCount: 0 });
    renderPage();
    await screen.findByText(/Kitapçık A Soru 1 → Kitapçık B Soru 2/);
    await user.click(screen.getAllByRole('button', { name: 'Onayla' })[0]);
    await waitFor(() => expect(decideCancellationSuggestion).toHaveBeenCalledWith('e1', 's1', 'approve'));
    await user.click(screen.getAllByRole('button', { name: 'Reddet' })[1]);
    await waitFor(() => expect(decideCancellationSuggestion).toHaveBeenCalledWith('e1', 's2', 'reject'));
  });
});
