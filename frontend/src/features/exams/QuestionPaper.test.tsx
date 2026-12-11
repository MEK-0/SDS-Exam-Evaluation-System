// Soru dosyası yükleme, önizleme, onay, tamamlanmış sınav kilidi ve cevap anahtarına aktarım davranışlarını doğrular.
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ReactElement } from 'react';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as examApi from '../../services/examApi';
import * as outcomeApi from '../../services/outcomeSuggestionApi';
import * as paperApi from '../../services/questionPaperApi';
import type { AnswerKey, Exam, QuestionPaper, QuestionPaperAiParse, QuestionPaperApproval, QuestionPaperPreview } from '../../types/api';
import { actionLabel } from '../admin/auditLabels';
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
  aiParseQuestionPaper: vi.fn(),
}));
vi.mock('../../services/outcomeSuggestionApi', () => ({
  getOutcomeSuggestionStatus: vi.fn(),
  requestOutcomeSuggestions: vi.fn(),
  reportAcceptedSuggestions: vi.fn(),
}));

const paper: QuestionPaper = { id: 'p1', versionNo: 1, fileName: 'sorular.docx', format: 'Docx', sizeBytes: 2048, isParseable: true, parseError: null, uploadedAt: '2026-01-01T00:00:00Z', uploadedByName: 'Öğretim Üyesi' };

const preview: QuestionPaperPreview = {
  paper,
  result: {
    parsed: true,
    error: null,
    warnings: ['Word otomatik numaralandırması okunamadı.'],
    questions: [{ number: 1, text: 'Birinci soru', options: [{ label: 'A', text: 'Bir' }, { label: 'B', text: null }], answer: null, points: null, notes: [], unreadable: [{ field: 'answer', reason: 'Cevap bulunamadı.' }, { field: 'option:B', reason: 'Şık metni okunamadı.' }, { field: 'points', reason: 'Puan bilgisi okunamadı.' }] }],
  },
};

const aiParse: QuestionPaperAiParse = {
  model: 'gemini-test',
  parsedAt: '2026-01-02T00:00:00Z',
  result: {
    parsed: true,
    error: null,
    warnings: ['Puanların toplamı 100 değil (50).'],
    questions: [{
      number: 1,
      text: 'Yapay zekâ sorusu',
      options: [{ label: 'A', text: 'Bir' }, { label: 'B', text: 'İki' }],
      answer: null,
      points: 50,
      page: 2,
      notes: [],
      unreadable: [{ field: 'answer', reason: 'Kâğıtta işaretli doğru cevap bulunamadı.' }],
    }],
  },
};

const approval: QuestionPaperApproval = {
  id: 'a1',
  questionPaperId: 'p1',
  versionNo: 1,
  approvedAt: '2026-01-01T00:00:00Z',
  approvedByName: 'Öğretim Üyesi',
  source: 'Rule',
  aiModel: null,
  questions: [
    { number: 1, text: null, options: [], answer: 'C', points: 70 },
    { number: 2, text: null, options: [], answer: null, points: 30 },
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

function setExam(status: Exam['status'], evaluationType: Exam['evaluationType'] = 'MultipleChoice') {
  vi.mocked(examApi.getExam).mockResolvedValue({ id: 'e1', courseId: 'c1', status, evaluationType } as Exam);
}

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

const pressed = (booklet: HTMLElement) => within(booklet)
  .getAllByRole('button', { pressed: true })
  .map(button => button.textContent);

const bookletSection = (code: string) => screen.getByRole('heading', { name: `Kitapçık ${code}` }).closest('section') as HTMLElement;

beforeEach(() => {
  vi.resetAllMocks();
  setExam('Draft');
  vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({ papers: [paper], approval: null });
  vi.mocked(paperApi.getQuestionPaperPreview).mockResolvedValue(preview);
  vi.mocked(paperApi.uploadQuestionPaper).mockResolvedValue(preview);
  vi.mocked(paperApi.approveQuestionPaper).mockResolvedValue(approval);
  vi.mocked(outcomeApi.getOutcomeSuggestionStatus).mockResolvedValue({ isConfigured: true, model: 'gemini-test', hasQuestionPaper: true, message: null });
  vi.mocked(paperApi.aiParseQuestionPaper).mockResolvedValue(aiParse);
  vi.mocked(examApi.getAnswerKey).mockResolvedValue(answerKey);
  vi.mocked(examApi.getAnswerKeyVersions).mockResolvedValue([]);
  vi.mocked(examApi.getOpticalRecords).mockResolvedValue([]);
});

describe('Sınav kağıdı', () => {
  it('KK5_Y3_9_UnreadableFieldsAreMarkedAndLeftEmpty', async () => {
    const user = await openSection();
    await user.click(await screen.findByRole('button', { name: 'Sürüm 1 sonuçlarını incele' }));
    expect(await screen.findByText('okunamadı: Cevap bulunamadı.')).toBeInTheDocument();
    expect(screen.getByText('okunamadı: Şık metni okunamadı.')).toBeInTheDocument();
    expect(screen.getByText('Word otomatik numaralandırması okunamadı.')).toBeInTheDocument();
    expect(screen.getByLabelText('Soru 1 cevabı')).toHaveValue('');
    expect(screen.getByLabelText('Soru 1 puanı')).toHaveValue('');
    expect(screen.getByLabelText('Soru 1 B şıkkı')).toHaveValue('');
    expect(paperApi.approveQuestionPaper).not.toHaveBeenCalled();
  });

  it('KK5_Y3_10_CorrectedValuesAreSavedOnlyOnApproval', async () => {
    const user = await openSection();
    await user.upload(await screen.findByLabelText('Sınav kağıdı dosyası'), new File(['x'], 'sorular.docx'));
    await user.selectOptions(await screen.findByLabelText('Soru 1 cevabı'), 'B');
    await user.type(screen.getByLabelText('Soru 1 puanı'), '2,5');
    expect(paperApi.approveQuestionPaper).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Onayla' }));
    await waitFor(() => expect(paperApi.approveQuestionPaper).toHaveBeenCalledWith('e1', 'p1', [
      { number: 1, text: 'Birinci soru', options: [{ label: 'A', text: 'Bir' }, { label: 'B', text: null }], answer: 'B', points: 2.5 },
    ]));
    expect(examApi.updateAnswerKey).not.toHaveBeenCalled();
  });

  it('Y3_3_QuestionPaperAuditActionsHaveTurkishLabels', () => {
    expect(actionLabel('QuestionPaperUploaded')).toBe('Sınav kağıdı yüklendi');
    expect(actionLabel('QuestionPaperApproved')).toBe('Sınav kağıdı soruları onaylandı');
  });

  it('Y3_3_RejectsOtherFileTypesAndOversizedFiles', async () => {
    await openSection();
    const input = await screen.findByLabelText('Sınav kağıdı dosyası');
    const user = userEvent.setup({ applyAccept: false });
    await user.upload(input, new File(['x'], 'sorular.txt'));
    expect(screen.getByRole('alert')).toHaveTextContent('yalnızca .pdf veya .docx');
    const large = new File(['x'], 'buyuk.pdf');
    Object.defineProperty(large, 'size', { value: 10 * 1024 * 1024 + 1 });
    await user.upload(input, large);
    expect(screen.getByRole('alert')).toHaveTextContent('10 MB');
    expect(paperApi.uploadQuestionPaper).not.toHaveBeenCalled();
  });

  it('Y3_3_CompletedExamBlocksUploadAndApprovalButAllowsDownload', async () => {
    setExam('Completed');
    vi.mocked(paperApi.downloadQuestionPaper).mockResolvedValue(new Blob(['x']));
    URL.createObjectURL = vi.fn(() => 'blob:x');
    URL.revokeObjectURL = vi.fn();
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => undefined);
    const user = await openSection();
    await user.click(await screen.findByRole('button', { name: 'Sürüm 1 sonuçlarını incele' }));
    expect(await screen.findByRole('button', { name: 'Onayla' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Sınav Kağıdı Yükle' })).toBeDisabled();
    await user.click(screen.getByRole('button', { name: 'Sürüm 1 indir' }));
    await waitFor(() => expect(paperApi.downloadQuestionPaper).toHaveBeenCalledWith('e1', 'p1'));
    await waitFor(() => expect(click).toHaveBeenCalled());
    click.mockRestore();
  });

  it('Y3_3_ShowsErrorWithRetryAndEmptyState', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockRejectedValueOnce(new Error('ağ')).mockResolvedValue({ papers: [], approval: null });
    const user = await openSection();
    await user.click(await screen.findByRole('button', { name: 'Tekrar Dene' }));
    expect(await screen.findByText('Sınav kağıdı yok')).toBeInTheDocument();
  });

  it('KK5_Y8_5_ApprovedAnswersFillOnlyChosenBookletWithoutSaving', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({ papers: [paper], approval });
    vi.mocked(examApi.updateAnswerKey).mockResolvedValue(answerKey);
    const user = userEvent.setup();
    renderWith(<AnswerKeyPage />);
    await user.click(await screen.findByRole('button', { name: 'Kitapçık B için sınav kağıdından doldur' }));
    expect(await screen.findByText('Cevabı boş bırakılan sorular: 2.')).toBeInTheDocument();
    expect(pressed(bookletSection('B'))).toEqual(['C']);
    expect(pressed(bookletSection('A'))).toEqual(['A', 'A']);
    expect(examApi.updateAnswerKey).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));
    await waitFor(() => expect(examApi.updateAnswerKey).toHaveBeenCalled());
    const input = vi.mocked(examApi.updateAnswerKey).mock.calls[0][1];
    expect(input.booklets[1].questions.map(question => question.acceptedAnswers)).toEqual([['C'], []]);
  });

  it('KK5_Y8_5_MixedExamFillsOpticalSectionOnlyAndSaysSo', async () => {
    setExam('Draft', 'Mixed');
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({
      papers: [paper],
      approval: { ...approval, questions: [...approval.questions, { number: 3, text: null, options: [], answer: null, points: 40 }] },
    });
    vi.mocked(examApi.getAnswerKey).mockResolvedValue({ ...answerKey, manualQuestions: [{ questionNumber: 3, points: 20 }] });
    const user = userEvent.setup();
    renderWith(<AnswerKeyPage />);
    await user.click(await screen.findByRole('button', { name: 'Kitapçık A için sınav kağıdından doldur' }));
    expect(await screen.findByText(/yalnız optik bölüm dolduruldu/)).toBeInTheDocument();
    expect(screen.getByLabelText('Soru 3 azami puanı')).toHaveValue('20');
  });

  it('KK5_Y3_10_WithoutApprovalBookletIsUnchanged', async () => {
    const user = userEvent.setup();
    renderWith(<AnswerKeyPage />);
    await user.click(await screen.findByRole('button', { name: 'Kitapçık A için sınav kağıdından doldur' }));
    expect(await screen.findByText(/Onaylanmış sınav kağıdı yok/)).toBeInTheDocument();
    expect(pressed(bookletSection('A'))).toEqual(['A', 'A']);
  });
});

describe('Yapay zekâ ile ayrıştırma', () => {
  async function openReview() {
    const user = await openSection();
    await user.click(await screen.findByRole('button', { name: 'Sürüm 1 sonuçlarını incele' }));
    await screen.findByLabelText('Soru 1 cevabı');
    return user;
  }

  it('K34_AiButtonIsEnabledAndSourceStartsAsRuleBased', async () => {
    await openReview();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' })).toBeEnabled();
    expect(screen.getByText('Kaynak: Kural tabanlı ayrıştırma')).toBeInTheDocument();
  });

  it('K34_AiButtonIsDisabledWithMessageWhenAiIsOff', async () => {
    vi.mocked(outcomeApi.getOutcomeSuggestionStatus).mockResolvedValue({ isConfigured: false, model: null, hasQuestionPaper: true, message: 'Yapay zekâ yapılandırılmamış.' });
    await openReview();
    expect(await screen.findByText('Yapay zekâ yapılandırılmamış.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' })).toBeDisabled();
    expect(screen.getByLabelText('Soru 1 cevabı')).toBeEnabled();
  });

  it('K34_AiButtonIsDisabledWhenExamIsReadOnly', async () => {
    setExam('Completed');
    await openReview();
    expect(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' })).toBeDisabled();
  });

  it('K34_AiResultShowsSourceLabelPageAndRedUnreadableAndSavesNothing', async () => {
    const user = await openReview();
    await user.click(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' }));
    expect(await screen.findByText('Kaynak: Yapay zekâ ile ayrıştırıldı (model: gemini-test)')).toBeInTheDocument();
    const unreadable = screen.getByText('okunamadı: Kâğıtta işaretli doğru cevap bulunamadı.');
    expect(unreadable).toHaveClass('text-red-700');
    expect(screen.getByLabelText('Soru 1 cevabı')).toHaveValue('');
    expect(screen.getByLabelText('Soru 1 cevabı')).toHaveClass('border-red-300');
    expect(screen.getByText('Sayfa 2')).toBeInTheDocument();
    expect(screen.getByText('Puanların toplamı 100 değil (50).')).toBeInTheDocument();
    expect(paperApi.aiParseQuestionPaper).toHaveBeenCalledWith('e1', 'p1');
    expect(paperApi.approveQuestionPaper).not.toHaveBeenCalled();
    expect(examApi.updateAnswerKey).not.toHaveBeenCalled();
  });

  it('Y_EvidenceShowsSourceLabelWithTooltipAndHidesItWhenUserChangesAnswer', async () => {
    const withEvidence: QuestionPaperAiParse = {
      ...aiParse,
      result: {
        ...aiParse.result,
        questions: [
          { ...aiParse.result.questions[0], answer: 'E', answerSource: 'marked_on_paper', answerEvidence: 'Doğru cevap: E', answerEvidencePage: 3, unreadable: [] },
          { ...aiParse.result.questions[0], number: 2, answer: 'A', answerSource: 'answer_table', answerEvidence: '2 | A', answerEvidencePage: null, unreadable: [] },
        ],
      },
    };
    vi.mocked(paperApi.aiParseQuestionPaper).mockResolvedValue(withEvidence);
    const user = await openReview();
    await user.click(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' }));
    const marked = await screen.findByText('kâğıtta işaretli');
    expect(marked).toHaveAttribute('title', 'Kanıt: "Doğru cevap: E" · Sayfa 3');
    expect(screen.getByText('cevap tablosu')).toHaveAttribute('title', 'Kanıt: "2 | A"');
    await user.selectOptions(screen.getByLabelText('Soru 1 cevabı'), 'B');
    expect(screen.queryByText('kâğıtta işaretli')).not.toBeInTheDocument();
  });

  it('K34_UserCorrectsAiResultAndApprovalSendsCorrectedQuestions', async () => {
    const user = await openReview();
    await user.click(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' }));
    await user.selectOptions(await screen.findByLabelText('Soru 1 cevabı'), 'B');
    expect(paperApi.approveQuestionPaper).not.toHaveBeenCalled();
    await user.click(screen.getByRole('button', { name: 'Onayla' }));
    await waitFor(() => expect(paperApi.approveQuestionPaper).toHaveBeenCalledWith('e1', 'p1', [
      { number: 1, text: 'Yapay zekâ sorusu', options: [{ label: 'A', text: 'Bir' }, { label: 'B', text: 'İki' }], answer: 'B', points: 50 },
    ]));
    expect(examApi.updateAnswerKey).not.toHaveBeenCalled();
  });

  it('K34_AiErrorShowsMessageAndKeepsRuleResultAndManualEditing', async () => {
    vi.mocked(paperApi.aiParseQuestionPaper).mockRejectedValue(new Error('Yapay zekâ kullanım kotası doldu.'));
    const user = await openReview();
    await user.click(screen.getByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' }));
    expect(await screen.findByText('Yapay zekâ kullanım kotası doldu.')).toBeInTheDocument();
    expect(screen.getByText('Kaynak: Kural tabanlı ayrıştırma')).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText('Soru 1 cevabı'), 'C');
    expect(screen.getByLabelText('Soru 1 cevabı')).toHaveValue('C');
    expect(screen.getByRole('button', { name: 'Onayla' })).toBeEnabled();
  });

  it('K34_UnparseablePaperOffersAiReviewAndShowsApprovalSource', async () => {
    vi.mocked(paperApi.getQuestionPapers).mockResolvedValue({ papers: [{ ...paper, isParseable: false, parseError: 'Metin çıkarılamadı.' }], approval: { ...approval, questionPaperId: 'p1', source: 'Ai', aiModel: 'gemini-test' } });
    vi.mocked(paperApi.getQuestionPaperPreview).mockResolvedValue({ paper, result: { parsed: false, error: 'Metin çıkarılamadı.', questions: [], warnings: [] } });
    const user = await openSection();
    expect(await screen.findByText(/Kaynak: Yapay zekâ \(model: gemini-test\)/)).toBeInTheDocument();
    await user.click(await screen.findByRole('button', { name: 'Sürüm 1 yapay zekâ ile incele' }));
    const button = await screen.findByRole('button', { name: 'Yapay Zekâ ile Ayrıştır' });
    expect(button).toBeEnabled();
    await user.click(button);
    expect(await screen.findByText('Kaynak: Yapay zekâ ile ayrıştırıldı (model: gemini-test)')).toBeInTheDocument();
  });
});
