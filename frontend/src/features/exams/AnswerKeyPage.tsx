/* Çoktan seçmeli sınavın cevap anahtarı, puan dağıtımı, iptal soruları ve iptal önerilerini yönetir. */
import { Check, CircleAlert, Save } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { useAnswerKey, useDecideCancellationSuggestion, useExam, useOpticalRecords, useUpdateAnswerKey } from '../../hooks/useExams';
import type { AnswerKey, QuestionCancellationPolicy } from '../../types/api';
import { AnswerKeyBookletCard } from './AnswerKeyBookletCard';
import { useLoadQuestionPaperApproval, useQuestionPapers } from '../../hooks/useQuestionPapers';
import { useTermLock } from '../../hooks/useTermLock';
import { applyPaperAnswers, applyPaperPoints, describePaperFill } from './questionPaperState';
import {
  answerOptions,
  bookletsFromKey,
  buildAnswerKeyInput,
  createBooklets,
  evenPoints,
  formatPoint,
  parsePoint,
  manualPointsError,
  maximumBookletCount,
  pointsFromKey,
  resizePoints,
  type BookletState,
} from './answerKeyState';
import { AnswerKeyVersionHistory } from './AnswerKeyVersionHistory';
import { CancellationSuggestionsPanel } from './CancellationSuggestionsPanel';
import { ConfirmDialog } from '../../components/ui/ConfirmDialog';
import { readScoreResetCount } from '../../services/apiError';
import { QuestionPointsEditor } from './QuestionPointsEditor';
import { sumPoints } from './questionScoreState';
import { useExamWizard } from './useExamWizard';
import { usePageTour } from '../tour/usePageTour';
import { PAGE_TOURS } from '../tour/tourSteps';

export function AnswerKeyPage() {
  usePageTour(PAGE_TOURS.answerKey);
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { courseId = '', examType = '' } = useParams();
  const examId = searchParams.get('examId') ?? '';
  const answerKeyQuery = useAnswerKey(examId);
  const opticalRecordsQuery = useOpticalRecords(examId);
  const updateMutation = useUpdateAnswerKey(examId);
  const decideMutation = useDecideCancellationSuggestion(examId);
  const examQuery = useExam(examId);
  const approvalMutation = useLoadQuestionPaperApproval(examId);
  const papersQuery = useQuestionPapers(examId);
  const [fillMessages, setFillMessages] = useState<string[]>([]);
  const wizard = useExamWizard(examId);
  const { isLocked } = useTermLock(courseId);
  const mixed = wizard.isMixed;
  const [openPoints, setOpenPoints] = useState<string[]>([]);
  const [maximumScore, setMaximumScore] = useState('100');
  const [questionCount, setQuestionCount] = useState('25');
  const [bookletCount, setBookletCount] = useState('2');
  const [allowMultipleAnswers, setAllowMultipleAnswers] = useState(false);
  const [dynamicScoring, setDynamicScoring] = useState(true);
  const [manualPoints, setManualPoints] = useState<string[]>([]);
  const [booklets, setBooklets] = useState<BookletState[]>([]);

  useEffect(() => {
    const key = answerKeyQuery.data;
    if (!key) return;
    if (!key.questionCount) {
      setOpenPoints([]);
      setBooklets(createBooklets(25, 2, []));
      return;
    }
    hydrate(key);
  }, [answerKeyQuery.data]);

  function hydrate(key: AnswerKey) {
    setMaximumScore(String(key.maximumScore));
    setQuestionCount(String(key.questionCount));
    setBookletCount(String(Math.max(key.booklets.length, 1)));
    setAllowMultipleAnswers(key.allowMultipleAnswers);
    setDynamicScoring(key.dynamicScoring);
    setManualPoints(pointsFromKey(key));
    setBooklets(bookletsFromKey(key));
    setOpenPoints(key.manualQuestions?.map(question => String(question.points)) ?? []);
  }

  if (answerKeyQuery.isLoading) return <LoadingState label="Cevap anahtarı yükleniyor..." />;
  if (answerKeyQuery.isError || !answerKeyQuery.data) {
    return (
      <Card className="p-6">
        <p className="text-sm text-red-700">Cevap anahtarı yüklenemedi. Sınav bulunamadı veya erişim yetkiniz yok.</p>
        <Button className="mt-4" onClick={() => answerKeyQuery.refetch()}>Tekrar Dene</Button>
      </Card>
    );
  }

  const parsedMaximumScore = Number(maximumScore.replace(',', '.'));
  const maximumScoreValid = Number.isFinite(parsedMaximumScore) && parsedMaximumScore > 0;
  const count = Number(questionCount);
  const countValid = Number.isInteger(count) && count > 0;
  const openTotal = mixed ? sumPoints(openPoints) : 0;
  const opticalMaximum = parsedMaximumScore - openTotal;
  const openPointsError = mixed && maximumScoreValid ? describeOpenPointsError(openPoints, opticalMaximum) : null;
  const pointsError = !dynamicScoring && maximumScoreValid && countValid ? manualPointsError(manualPoints, opticalMaximum) : null;
  const completed = examQuery.data?.status === 'Completed';
  const resetCount = readScoreResetCount(updateMutation.error);
  const readOnly = completed || isLocked;
  const canSave = !readOnly && maximumScoreValid && countValid && pointsError === null && openPointsError === null && !updateMutation.isPending;
  const savedKey = updateMutation.data ?? answerKeyQuery.data;
  const droppedLinkCount = updateMutation.data?.droppedOutcomeLinkCount ?? 0;
  const validationMessage = updateMutation.error instanceof Error ? updateMutation.error.message : 'Cevap anahtarı kaydedilemedi.';
  const missingAnswerCount = countMissingAnswers(booklets);
  const suggestions = answerKeyQuery.data.cancellationSuggestions;
  const decideError = decideMutation.error instanceof Error ? decideMutation.error.message : null;

  const createStructure = () => {
    const numberOfBooklets = Number(bookletCount);
    const validBookletCount = Number.isInteger(numberOfBooklets) && numberOfBooklets > 0 && numberOfBooklets <= maximumBookletCount;
    if (!countValid || !validBookletCount) return;
    setBooklets(createBooklets(count, numberOfBooklets, booklets));
    setManualPoints(resizePoints(manualPoints, count, opticalMaximum));
  };

  const changeDynamicScoring = (enabled: boolean) => {
    setDynamicScoring(enabled);
    if (!enabled && manualPoints.length !== count && countValid) setManualPoints(evenPoints(opticalMaximum, count).map(String));
  };

  const updateQuestion = (bookletIndex: number, questionIndex: number, patch: (question: BookletState['questions'][number]) => BookletState['questions'][number]) => {
    setBooklets(current => current.map((booklet, index) => {
      if (index !== bookletIndex) return booklet;
      return { ...booklet, questions: booklet.questions.map((question, itemIndex) => (itemIndex === questionIndex ? patch(question) : question)) };
    }));
  };

  const toggleAnswer = (bookletIndex: number, questionIndex: number, answer: string) => {
    updateQuestion(bookletIndex, questionIndex, question => {
      const multiple = allowMultipleAnswers || question.status === 'Cancelled';
      if (!multiple) return { ...question, acceptedAnswers: [answer] };
      const accepted = question.acceptedAnswers.includes(answer)
        ? question.acceptedAnswers.filter(item => item !== answer)
        : [...question.acceptedAnswers, answer];
      return { ...question, acceptedAnswers: accepted };
    });
  };

  const toggleCancel = (bookletIndex: number, questionIndex: number) => {
    updateQuestion(bookletIndex, questionIndex, question => ({ ...question, status: question.status === 'Cancelled' ? 'Active' : 'Cancelled' }));
  };

  const changePolicy = (bookletIndex: number, questionIndex: number, policy: QuestionCancellationPolicy) => {
    updateQuestion(bookletIndex, questionIndex, question => ({ ...question, cancellationPolicy: policy }));
  };

  const changePoint = (questionNumber: number, value: string) => {
    setManualPoints(current => current.map((item, index) => (index === questionNumber - 1 ? value : item)));
  };

  const selectOpticalRecord = (bookletIndex: number, recordId: string) => {
    const record = opticalRecordsQuery.data?.find(item => item.id === recordId);
    if (!record) return;
    setBooklets(current => current.map((booklet, index) => {
      if (index !== bookletIndex) return booklet;
      const questions = booklet.questions.map((question, questionIndex) => {
        const letter = record.answers[questionIndex]?.toUpperCase();
        return { ...question, acceptedAnswers: answerOptions.includes(letter) ? [letter] : [] };
      });
      return { ...booklet, questions };
    }));
  };

  const paperStatuses = papersQuery.data?.booklets ?? [];
  const fillBlockedReason = (bookletCode: string): string | null => {
    if (paperStatuses.length < 2) return null;
    const status = paperStatuses.find(item => item.bookletCode === bookletCode);
    return status && !status.approval ? `${bookletCode} kitapçığının sınav kâğıdı onaylanmamış.` : null;
  };

  const fillFromPaper = async (bookletIndex: number) => {
    setFillMessages([]);
    const booklet = booklets[bookletIndex];
    if (!booklet) return;
    const approval = await approvalMutation.mutateAsync(booklet.bookletCode).catch(() => undefined);
    if (approval === undefined) return;
    if (approval === null) {
      const owner = booklets.length > 1 ? ` (Kitapçık ${booklet.bookletCode})` : '';
      setFillMessages([`Onaylanmış sınav kağıdı yok${owner}. Dosya Yükleme adımında sınav kağıdını yükleyip onaylayın.`]);
      return;
    }
    setBooklets(current => current.map((item, index) => (index === bookletIndex ? applyPaperAnswers(item, approval.questions) : item)));
    if (!dynamicScoring) setManualPoints(current => applyPaperPoints(current, booklet, approval.questions));
    setFillMessages(describePaperFill(booklet, approval, { dynamicScoring, mixed }));
  };

  const save = async (confirmScoreReset = false) => {
    if (!canSave) return;
    setFillMessages([]);
    const input = buildAnswerKeyInput({
      maximumScore: parsedMaximumScore,
      questionCount: count,
      dynamicScoring,
      allowMultipleAnswers,
      manualPoints,
      booklets,
      ...(mixed ? { openPoints } : {}),
      confirmScoreReset,
    });
    await updateMutation.mutateAsync(input).catch(() => undefined);
  };

  const goBack = () => {
    if (window.confirm('Kaydedilmemiş cevap anahtarı değişiklikleri kaybolabilir. Geri dönmek istiyor musunuz?')) {
      navigate(`/course/${courseId}/exam/${examType}/new?examId=${examId}`);
    }
  };

  return (
    <div className="grid min-w-0 grid-cols-1 gap-7">
      <StepIndicator steps={wizard.steps} currentStep={2} />
      {completed && <p role="status" className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">Sınav tamamlandığı için cevap anahtarı değiştirilemez ve kaydedilemez. Düzeltme gerekiyorsa Not Düzenleme adımında gerekçeli not düzeltmesi kullanın.</p>}
      <Card className="p-5 sm:p-8">
        <fieldset disabled={isLocked} className="contents">
        <div className="grid gap-4 border-b border-slate-200 pb-5 md:grid-cols-[1fr_1fr_1.6fr]">
          <NumberField label="Maksimum Puan" value={maximumScore} onChange={setMaximumScore} step="any" error={maximumScoreValid ? undefined : 'Maksimum puan sıfırdan büyük bir sayı olmalıdır.'} />
          <NumberField label="Soru Sayısı" value={questionCount} onChange={setQuestionCount} />
          <NumberField label={`Kitapçık Sayısı (A-${String.fromCharCode(64 + Math.min(Math.max(Number(bookletCount) || 1, 1), maximumBookletCount))})`} value={bookletCount} onChange={setBookletCount} max={String(maximumBookletCount)} />
        </div>
        <div className="mt-4 flex flex-wrap items-center gap-4">
          <Button onClick={createStructure}>Soruları Oluştur / Güncelle</Button>
          <label className="inline-flex items-center gap-2 text-sm font-medium text-ink">
            <input type="checkbox" checked={dynamicScoring} onChange={event => changeDynamicScoring(event.target.checked)} className="accent-brand-500" />
            Puanları Dinamik Dağıt
          </label>
          <label className="inline-flex items-center gap-2 text-sm text-ink">
            <input type="checkbox" checked={allowMultipleAnswers} onChange={event => setAllowMultipleAnswers(event.target.checked)} className="accent-brand-500" />
            Birden fazla şıkkı doğru kabul et
          </label>
          {dynamicScoring && <span className="text-sm text-slate-500">Soru başına puan: {countValid && maximumScoreValid ? formatPoint(opticalMaximum / count) : '—'}</span>}
        </div>
        {mixed && openPoints.length === 0 && !completed && <p role="status" className="mt-4 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">Karma sınavda ilerlemek için en az bir açık uçlu soru tanımlayın.</p>}
        {pointsError && <p className="mt-4 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">{pointsError}</p>}
        {booklets.length === 0 && <div className="mt-6 rounded-xl border border-brand-100 bg-brand-50 p-4 text-sm text-brand-700">Soru sayısını ve kitapçık sayısını seçip soruları oluşturun.</div>}
        {approvalMutation.isPending && <LoadingState label="Onaylı sınav kağıdı alınıyor..." />}
        {approvalMutation.isError && <p role="alert" className="mt-5 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">Onaylı sınav kağıdı alınamadı. Cevap anahtarı değiştirilmedi; yeniden deneyin.</p>}
        {fillMessages.length > 0 && (
          <div role="status" className="mt-5 grid gap-1 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
            {fillMessages.map(message => <p key={message}>{message}</p>)}
          </div>
        )}
        <div data-tour="booklet-cards" className="mt-6 grid gap-6 xl:grid-cols-2">
          {booklets.map((booklet, bookletIndex) => (
            <AnswerKeyBookletCard
              key={booklet.bookletCode}
              booklet={booklet}
              bookletIndex={bookletIndex}
              dynamicScoring={dynamicScoring}
              evenPoint={maximumScoreValid && booklet.questions.length > 0 ? opticalMaximum / booklet.questions.length : 0}
              manualPoints={manualPoints}
              records={opticalRecordsQuery.data ?? []}
              fillDisabled={readOnly || approvalMutation.isPending}
              fillBlockedReason={fillBlockedReason(booklet.bookletCode)}
              onFillFromPaper={index => void fillFromPaper(index)}
              onRecordSelect={selectOpticalRecord}
              onAnswerToggle={toggleAnswer}
              onPointChange={changePoint}
              onToggleCancel={toggleCancel}
              onPolicyChange={changePolicy}
            />
          ))}
        </div>
        {mixed && (
          <div className="mt-6 rounded-xl border border-slate-200 p-4">
            <p className="text-sm text-slate-600">
              Maksimum puan iki bölümün toplamıdır: Optik bölüm <strong>{maximumScoreValid ? formatPoint(opticalMaximum) : '—'}</strong> + Açık uçlu bölüm <strong>{formatPoint(openTotal)}</strong>
            </p>
            <QuestionPointsEditor
              title="Açık Uçlu Sorular"
              points={openPoints}
              total={openTotal}
              target={null}
              disabled={readOnly}
              firstQuestionNumber={(countValid ? count : 0) + 1}
              onChange={(index, value) => setOpenPoints(current => current.map((item, itemIndex) => (itemIndex === index ? value : item)))}
              actions={<>
                <Button variant="secondary" disabled={readOnly} onClick={() => setOpenPoints(current => [...current, '10'])}>Açık Uçlu Soru Ekle</Button>
                <Button variant="ghost" disabled={readOnly || openPoints.length === 0} onClick={() => setOpenPoints(current => current.slice(0, -1))}>Son Soruyu Kaldır</Button>
              </>}
            />
            {openPointsError && <p role="alert" className="mt-3 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">{openPointsError}</p>}
          </div>
        )}
        <CancellationSuggestionsPanel suggestions={suggestions} busy={isLocked || decideMutation.isPending} onDecide={(suggestionId, decision) => decideMutation.mutate({ suggestionId, decision })} />
        </fieldset>
        {decideError && <p className="mt-3 flex items-center gap-2 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700"><CircleAlert size={16} />{decideError}</p>}
        {missingAnswerCount > 0 && <p className="mt-5 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">{missingAnswerCount} soruda cevap seçilmedi. Tüm kitapçıklar için cevapları seçin veya her kitapçıkta Optikten seç kullanın.</p>}
        {updateMutation.isError && resetCount === null && <p className="mt-5 flex items-center gap-2 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700"><CircleAlert size={16} />{validationMessage}</p>}
        {updateMutation.isSuccess && droppedLinkCount > 0 && <p role="alert" className="mt-5 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">Soru sayısı değiştiği için {droppedLinkCount} öğrenme çıktısı eşleştirmesi kaldırıldı. Geçerli eşleştirmeler korundu; kitapçık soru eşlemeleri sıfırlandı.</p>}
        {updateMutation.isSuccess && <p className="mt-5 rounded-lg border border-green-100 bg-green-50 p-3 text-sm text-green-700"><Check size={16} className="mr-1 inline" />Cevap anahtarı kaydedildi.</p>}
        <div className="mt-6 flex flex-wrap items-center justify-between gap-3">
          <Button variant="secondary" onClick={goBack}>Geri</Button>
          <div data-tour="answer-key-approve" className="flex flex-wrap items-center gap-3">
            <Button variant="secondary" onClick={() => void save()} disabled={!canSave}><Save size={16} />{updateMutation.isPending ? 'Kaydediliyor...' : 'Kaydet'}</Button>
            <span className="text-sm text-slate-500">Durum: {savedKey.status === 'Validated' ? 'Doğrulandı' : 'Taslak'}</span>
            <Button onClick={() => navigate(`/course/${courseId}/exam/${examType}/matching?examId=${examId}`)} disabled={!savedKey.isComplete}>İleri</Button>
          </div>
        </div>
      </Card>
      <AnswerKeyVersionHistory examId={examId} />
      <ConfirmDialog
        open={resetCount !== null}
        title="Girilen puanlar silinecek"
        message={`${resetCount} öğrencinin girilmiş açık uçlu puanı silinecek. Cevap anahtarı kaydedilsin mi?`}
        confirmLabel="Puanları Sil ve Kaydet"
        pending={updateMutation.isPending}
        onConfirm={() => void save(true)}
        onClose={() => updateMutation.reset()}
      />
    </div>
  );
}

function describeOpenPointsError(points: string[], opticalMaximum: number): string | null {
  if (points.length === 0) return null;
  if (points.some(value => !Number.isFinite(parsePoint(value)) || parsePoint(value) <= 0)) return 'Her açık uçlu sorunun azami puanı sıfırdan büyük olmalıdır.';
  return opticalMaximum <= 0 ? 'Açık uçlu soruların toplamı maksimum puandan küçük olmalıdır.' : null;
}

function countMissingAnswers(booklets: BookletState[]): number {
  return booklets.reduce((total, booklet) => total + booklet.questions.filter(question => question.status === 'Active' && question.acceptedAnswers.length === 0).length, 0);
}

function NumberField({ label, value, onChange, step, max, error }: { label: string; value: string; onChange: (value: string) => void; step?: string; max?: string; error?: string }) {
  return (
    <label className="grid gap-1 text-xs font-medium text-slate-600">
      {label}
      <input type="number" min="1" max={max} step={step} value={value} onChange={event => onChange(event.target.value)} className="min-h-10 rounded-lg border border-slate-200 bg-slate-50 px-3 text-sm" />
      {error && <span className="text-xs text-red-700">{error}</span>}
    </label>
  );
}
