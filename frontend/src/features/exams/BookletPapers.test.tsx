// Sınav kâğıdının kitapçık başına yüklenmesini, kitapçığa göre gruplanmasını, onay bilgisini ve cevap anahtarı doldurmanın kitapçığa özel kâğıdı kullanmasını doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactElement } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import * as outcomeApi from '../../services/outcomeSuggestionApi';
import * as paperApi from '../../services/questionPaperApi';
import type { AnswerKey, Exam, QuestionPaper, QuestionPaperApproval, QuestionPaperList, QuestionPaperPreview } from '../../types/api';
import { AnswerKeyPage } from './AnswerKeyPage';
import { QuestionPaperSection } from './QuestionPaperSection';

vi.mock('../../services/examApi', () => ({
  getExam: vi.fn(),
  getAnswerKey: vi.fn(),
  getAnswerKeyVersions: vi.fn(),
  getOpticalRecords: vi.fn(),
  updateAnswerKey: vi.fn(),
}));
vi.mock('../../services/questionPaperApi', () => ({
  getQuestionPapers: vi.fn(),
  uploadQuestionPaper: vi.fn(),
  downloadQuestionPaper: vi.fn(),
  getQuestionPaperPreview: vi.fn(),
  approveQuestionPaper: vi.fn(),
  deleteQuestionPaper: vi.fn(),
  aiParseQuestionPaper: vi.fn(),
}));
vi.mock('../../services/outcomeSuggestionApi', () => ({
  getOutcomeSuggestionStatus: vi.fn(),
  requestOutcomeSuggestions: vi.fn(),
  reportAcceptedSuggestions: vi.fn(),
}));

const paper = (id: string, versionNo: number, bookletCode: string): QuestionPaper => ({
  id,
  versionNo,
  fileName: `${bookletCode}-sorular.pdf`,
  format: 'Pdf',
  sizeBytes: 2048,
  isParseable: true,
  parseError: null,
  uploadedAt: '2026-01-01T00:00:00Z',
  uploadedByName: 'Öğretim Üyesi',
  bookletCode,
});

const approvalFor = (paperId: string, bookletCode: string, answer: string): QuestionPaperApproval => ({
  id: `approval-${paperId}`,
  questionPaperId: paperId,
  versionNo: 1,
  approvedAt: '2026-01-01T00:00:00Z',
  approvedByName: 'Öğretim Üyesi',
  source: 'Rule',
  aiModel: null,
  bookletCode,
  questions: [{ number: 1, text: 'Soru', options: [], answer, points: null }, { number: 2, text: 'Soru', options: [], answer, points: null }],
});

const approvalA = approvalFor('pa', 'A', 'C');
const approvalB = approvalFor('pb', 'B', 'D');

const bothApproved: QuestionPaperList = {
  papers: [paper('pb', 2, 'B'), paper('pa', 1, 'A')],
  approval: approvalA,
  booklets: [
    { bookletCode: 'A', isReference: true, paperCount: 1, approval: approvalA },
    { bookletCode: 'B', isReference: false, paperCount: 1, approval: approvalB },
  ],
};

const onlyA: QuestionPaperList = {
  papers: [paper('pa', 1, 'A')],
  approval: approvalA,
  booklets: [
    { bookletCode: 'A', isReference: true, paperCount: 1, approval: approvalA },
    { bookletCode: 'B', isReference: false, paperCount: 0, approval: null },
  ],
};

const answerKey: AnswerKey = {
  id: 'k1',
  examId: 'e1',
  maximumScore: 100,
  questionCount: 2,
  dynamicScoring: true,
  allowMultipleAnswers: false,
  cancelledQuestionPolicy: 'ExcludeFromTotal',
  status: 'Draft',
  updatedAt: '2026-01-01T00:00:00Z',
  isComplete: false,
  questions: [],
  booklets: ['A', 'B'].map(code => ({
    id: code,
    bookletCode: code,
    questionCount: 2,
    questions: [1, 2].map(number => ({ id: `${code}${number}`, examQuestionId: `q${number}`, examQuestionNumber: number, displayQuestionNumber: number, acceptedAnswers: ['A'], points: 50, status: 'Active' as const, cancellationPolicy: 'AwardFullPoints' as const })),
  })),
  validationIssues: [],
  cancellationSuggestions: [],
  pendingCancellationSuggestionCount: 0,
  droppedOutcomeLinkCount: 0,
};

function renderWith(element: ReactElement) {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false }, mutations: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={['/course/c1/exam/final/answer-key?examId=e1']}>{element}</MemoryRouter>
    </QueryClientProvider>,
  );
}

async function openSection() {
  const user = userEvent.setup();
  renderWith(<QuestionPaperSection examId="e1" />);
  return user;
}

const pressed = (booklet: HTMLElement) => within(booklet).getAllByRole('button', { pressed: true }).map(button => button.textContent);
const bookletSection = (code: string) => screen.getByRole('heading', { name: `Kitapçık ${code}` }).closest('section') as HTMLElement;

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', courseId: 'c1', status: 'Draft', evaluationType: 'MultipleChoice' } as Exam);
  vi.mocked(examApi.getAnswerKey).mockResolvedValue(answerKey);
  vi.mocked(examApi.getAnswerKeyVersions).mockResolvedValue([]);
  vi.mocked(examApi.getOpticalRecords).mockResolvedValue([]);
  vi.mocked(outcomeApi.getOutcomeSuggestionStatus).mockResolvedValue({ isConfigured: false, model: null, hasQuestionPaper: false, message: null });
  vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(onlyA);
});

describe('Kitapçık başına sınav kâğıdı', () => {
  it('M9_6_GroupsPapersByBookletWithStatus', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(onlyA);
    await openSection();

    expect(await screen.findByRole('heading', { name: /A kitapçığı – onaylı/ })).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: /B kitapçığı – yüklenmedi/ })).toBeInTheDocument();
    const groupA = screen.getByRole('region', { name: 'A kitapçığı sınav kağıtları' });
    expect(within(groupA).getByText(/A-sorular.pdf/)).toBeInTheDocument();
    expect(within(groupA).getByText(/Onaylı sorular: 1. sürüm, 2 soru/)).toBeInTheDocument();
  });

  it('M9_6_ShowsUploadedButNotApprovedBooklet', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({
      ...onlyA,
      papers: [paper('pb', 2, 'B'), paper('pa', 1, 'A')],
      booklets: [onlyA.booklets![0], { bookletCode: 'B', isReference: false, paperCount: 1, approval: null }],
    });
    await openSection();

    expect(await screen.findByRole('heading', { name: /B kitapçığı – yüklendi, onaylanmadı/ })).toBeInTheDocument();
  });

  it('M9_13_EachBookletRowUploadsWithItsOwnBookletCode', async () => {
    const preview: QuestionPaperPreview = { paper: paper('pb', 2, 'B'), result: { parsed: true, error: null, warnings: [], questions: [] } };
    vi.mocked(paperApi.uploadQuestionPaper).mockResolvedValue(preview);
    vi.mocked(paperApi.getQuestionPaperPreview).mockResolvedValue(preview);
    const user = await openSection();

    expect(screen.queryByLabelText('Sınav kağıdı kitapçığı')).not.toBeInTheDocument();
    expect(await screen.findByRole('button', { name: 'A Kitapçığı Kâğıdı Yükle' })).toBeInTheDocument();
    await user.upload(screen.getByLabelText('B kitapçığı sınav kağıdı dosyası'), new File(['%PDF'], 'b.pdf', { type: 'application/pdf' }));

    await waitFor(() => expect(paperApi.uploadQuestionPaper).toHaveBeenCalledTimes(1));
    const call = vi.mocked(paperApi.uploadQuestionPaper).mock.calls[0];
    expect(call[0]).toBe('e1');
    expect(call[2]).toBe('B');
  });

  it('M9_13_ReferenceRowUploadsWithTheReferenceCode', async () => {
    const preview: QuestionPaperPreview = { paper: paper('pa', 1, 'A'), result: { parsed: true, error: null, warnings: [], questions: [] } };
    vi.mocked(paperApi.uploadQuestionPaper).mockResolvedValue(preview);
    vi.mocked(paperApi.getQuestionPaperPreview).mockResolvedValue(preview);
    const user = await openSection();

    await screen.findByRole('button', { name: 'B Kitapçığı Kâğıdı Yükle' });
    await user.upload(screen.getByLabelText('A kitapçığı sınav kağıdı dosyası'), new File(['%PDF'], 'a.pdf', { type: 'application/pdf' }));

    await waitFor(() => expect(vi.mocked(paperApi.uploadQuestionPaper).mock.calls[0][2]).toBe('A'));
  });

  it('M9_13_SectionIsOpenByDefaultAndHeaderSummarizesBookletStatus', async () => {
    renderWith(<QuestionPaperSection examId="e1" />);

    expect(await screen.findByRole('button', { name: 'Sınav Kağıdı (isteğe bağlı)' })).toHaveAttribute('aria-expanded', 'true');
    expect(await screen.findByLabelText('Sınav kağıdı durum özeti')).toHaveTextContent('A: onaylı, B: yüklenmedi');
    expect(screen.getByRole('button', { name: 'B Kitapçığı Kâğıdı Yükle' })).toBeInTheDocument();
  });

  it('M9_13_SectionCanStillBeCollapsed', async () => {
    const user = userEvent.setup();
    renderWith(<QuestionPaperSection examId="e1" />);

    await user.click(await screen.findByRole('button', { name: 'Sınav Kağıdı (isteğe bağlı)' }));

    expect(screen.queryByRole('button', { name: 'B Kitapçığı Kâğıdı Yükle' })).not.toBeInTheDocument();
  });

  it('M9_13_SingleBookletExamShowsOneUploadFieldAndNoSummary', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({ papers: [], approval: null, booklets: [{ bookletCode: 'A', isReference: true, paperCount: 0, approval: null }] });
    renderWith(<QuestionPaperSection examId="e1" />);

    expect(await screen.findByRole('button', { name: 'Sınav Kağıdı Yükle' })).toBeInTheDocument();
    expect(screen.queryByLabelText('Sınav kağıdı durum özeti')).not.toBeInTheDocument();
  });

  it('M9_15_DeleteAsksForConfirmationThenCallsTheApi', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(bothApproved);
    vi.mocked(paperApi.deleteQuestionPaper).mockResolvedValue(undefined);
    const user = await openSection();

    await user.click(await screen.findByRole('button', { name: 'Sürüm 2 sil' }));
    expect(paperApi.deleteQuestionPaper).not.toHaveBeenCalled();
    expect(screen.getByText(/B kitapçığı\) silinecek/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Sil' }));

    await waitFor(() => expect(paperApi.deleteQuestionPaper).toHaveBeenCalledWith('e1', 'pb'));
    await waitFor(() => expect(screen.queryByRole('button', { name: 'Vazgeç' })).not.toBeInTheDocument());
  });

  it('M9_15_CancellingTheConfirmationDeletesNothing', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(bothApproved);
    const user = await openSection();

    await user.click(await screen.findByRole('button', { name: 'Sürüm 1 sil' }));
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }));

    expect(paperApi.deleteQuestionPaper).not.toHaveBeenCalled();
  });

  it('M9_15_DeleteIsDisabledForCompletedExams', async () => {
    vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', courseId: 'c1', status: 'Completed', evaluationType: 'MultipleChoice' } as Exam);
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(bothApproved);
    await openSection();

    await waitFor(() => expect(screen.getByRole('button', { name: 'Sürüm 1 sil' })).toBeDisabled());
  });

  it('M9_15_ShowsServerErrorWhenDeleteIsRejected', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(bothApproved);
    vi.mocked(paperApi.deleteQuestionPaper).mockRejectedValue(new Error('Kapalı dönemde bu işlem yapılamaz.'));
    const user = await openSection();

    await user.click(await screen.findByRole('button', { name: 'Sürüm 1 sil' }));
    await user.click(screen.getByRole('button', { name: 'Sil' }));

    expect(await screen.findByText('Kapalı dönemde bu işlem yapılamaz.')).toBeInTheDocument();
  });

  it('M9_6_SingleBookletExamHasNoSelectorAndKeepsOldLayout', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({ papers: [{ ...paper('pa', 1, 'A'), bookletCode: null }], approval: approvalA, booklets: [{ bookletCode: 'A', isReference: true, paperCount: 1, approval: approvalA }] });
    await openSection();

    expect(await screen.findByText(/Sürüm 1 - A-sorular.pdf/)).toBeInTheDocument();
    expect(screen.queryByLabelText('Sınav kağıdı kitapçığı')).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Sınav Kağıdı Yükle' })).toBeInTheDocument();
  });

  it('M9_9_ShowsAutoSuggestionMessageAfterApprovingSecondBookletPaper', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(bothApproved);
    const preview: QuestionPaperPreview = {
      paper: paper('pb', 2, 'B'),
      result: { parsed: true, error: null, warnings: [], questions: [{ number: 1, text: 'Soru', options: [], answer: 'D', points: null, notes: [], unreadable: [] }] },
    };
    vi.mocked(paperApi.getQuestionPaperPreview).mockResolvedValue(preview);
    vi.mocked(paperApi.approveQuestionPaper).mockResolvedValue({
      ...approvalB,
      suggestion: { bookletCode: 'B', questionCount: 25, textMatched: 24, aiMatched: 1, unmatched: 0, message: "B kitapçığı kâğıdı onaylandı: 25 sorudan 24'ü metinle, 1'i yapay zekâ ile eşleşti. Eşleştirme adımında kontrol edip onaylayın." },
    });
    const user = await openSection();

    const groupB = await screen.findByRole('region', { name: 'B kitapçığı sınav kağıtları' });
    await user.click(within(groupB).getByRole('button', { name: 'Sürüm 2 sonuçlarını incele' }));
    await user.click(await screen.findByRole('button', { name: 'Onayla' }));

    expect(await screen.findByText(/25 sorudan 24'ü metinle, 1'i yapay zekâ ile eşleşti/)).toBeInTheDocument();
  });
});

describe('Cevap anahtarı doldurma kitapçığa özel kâğıdı kullanır', () => {
  it('M9_7_FillsEachBookletFromItsOwnApprovedPaper', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(bothApproved);
    const user = userEvent.setup();
    renderWith(<AnswerKeyPage />);

    await user.click(await screen.findByRole('button', { name: 'Kitapçık B için sınav kağıdından doldur' }));

    await waitFor(() => expect(pressed(bookletSection('B'))).toEqual(['D', 'D']));
    expect(pressed(bookletSection('A'))).toEqual(['A', 'A']);

    await user.click(screen.getByRole('button', { name: 'Kitapçık A için sınav kağıdından doldur' }));
    await waitFor(() => expect(pressed(bookletSection('A'))).toEqual(['C', 'C']));
  });

  it('M9_14_FillButtonIsDisabledWithReasonWhenThatBookletPaperIsNotApproved', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue(onlyA);
    renderWith(<AnswerKeyPage />);

    const button = await screen.findByRole('button', { name: 'Kitapçık B için sınav kağıdından doldur' });

    await waitFor(() => expect(button).toBeDisabled());
    expect(screen.getByText('B kitapçığının sınav kâğıdı onaylanmamış.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Kitapçık A için sınav kağıdından doldur' })).toBeEnabled();
    expect(pressed(bookletSection('B'))).toEqual(['A', 'A']);
  });
});
