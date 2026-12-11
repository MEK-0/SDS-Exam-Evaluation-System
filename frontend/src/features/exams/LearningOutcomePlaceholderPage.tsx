/* Öğrenme çıktısı ve soru ilişkilendirme adımını yönetir. */
import { useQueryClient } from '@tanstack/react-query';
import { BookOpen, Check, RotateCcw, Save } from 'lucide-react';
import { useEffect, useState } from 'react';
import { useNavigate, useParams, useSearchParams } from 'react-router-dom';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { LoadingState } from '../../components/ui/State';
import { StepIndicator } from '../../components/ui/StepIndicator';
import { useApplyReverseMapping, useCancellationSuggestions, useCompleteExam, useCreateLearningOutcome, useLearningOutcomePage, useSaveBookletMappings, useSaveOutcomeMappings } from '../../hooks/useExams';
import { useReportAcceptedSuggestions } from '../../hooks/useOutcomeSuggestions';
import { useTermLock } from '../../hooks/useTermLock';
import type { BookletQuestionMapping, LearningOutcomePage, LearningOutcomeQuestionMapping, OutcomeSuggestion } from '../../types/api';
import { BookletSuggestionPanel } from './BookletSuggestionPanel';
import { AiSuggestionPanel } from './AiSuggestionPanel';
import { suggestionPairs, type AcceptResult } from './aiSuggestions';
import { PendingSuggestionsNotice } from './CancellationSuggestionsPanel';
import { OutcomeMatrix } from './OutcomeMatrix';
import { OutcomeSetPanel } from './OutcomeSetPanel';
import { buildMappingPayload, invalidShareQuestions, readShares, type ShareValues } from './outcomeShares';
import { useExamWizard } from './useExamWizard';
import { usePageTour } from '../tour/usePageTour';
import { PAGE_TOURS } from '../tour/tourSteps';

export function LearningOutcomePlaceholderPage() {
  usePageTour(PAGE_TOURS.outcomes);
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();
  const { courseId = '', examType = '' } = useParams();
  const examId = searchParams.get('examId') ?? '';
  const queryClient = useQueryClient();
  const wizard = useExamWizard(examId);
  const { isLocked } = useTermLock(courseId);
  const pageQuery = useLearningOutcomePage(examId);
  const createOutcomeMutation = useCreateLearningOutcome(courseId);
  const saveBookletMutation = useSaveBookletMappings(examId);
  const saveOutcomeMutation = useSaveOutcomeMappings(examId);
  const completeMutation = useCompleteExam(examId);
  const reverseMutation = useApplyReverseMapping(examId);
  const suggestionsQuery = useCancellationSuggestions(examId);
  const pendingSuggestionCount = suggestionsQuery.data?.pendingCount ?? 0;
  const reportAccepted = useReportAcceptedSuggestions(examId);
  const [aiSuggestions, setAiSuggestions] = useState<OutcomeSuggestion[]>([]);
  const [description, setDescription] = useState('');
  const [bookletMappings, setBookletMappings] = useState<BookletQuestionMapping[]>([]);
  const [outcomeMappings, setOutcomeMappings] = useState<LearningOutcomeQuestionMapping[]>([]);
  const [shares, setShares] = useState<ShareValues>({});
  const [initialized, setInitialized] = useState(false);
  const [loadedOutcomeKey, setLoadedOutcomeKey] = useState<string | null>(null);
  const [showOutcomeSet, setShowOutcomeSet] = useState(false);
  const page = pageQuery.data;
  const outcomeKey = page?.outcomes.map(outcome => outcome.id).join('|') ?? null;

  useEffect(() => {
    if (!page || initialized) return;
    setBookletMappings(page.bookletMappings);
    setInitialized(true);
  }, [initialized, page]);

  useEffect(() => {
    if (!page || loadedOutcomeKey === outcomeKey) return;
    setOutcomeMappings(page.questionMappings);
    setShares(readShares(page.questionMappings));
    setLoadedOutcomeKey(outcomeKey);
  }, [loadedOutcomeKey, outcomeKey, page]);

  const error = pageQuery.error ?? createOutcomeMutation.error ?? saveBookletMutation.error ?? saveOutcomeMutation.error ?? completeMutation.error ?? reverseMutation.error;
  if (pageQuery.isLoading) return <><StepIndicator steps={wizard.steps} currentStep={wizard.steps.length} /><LoadingState label="Öğrenme çıktıları yükleniyor..." /></>;
  if (pageQuery.isError || !page) return <div className="grid gap-7"><StepIndicator steps={wizard.steps} currentStep={wizard.steps.length} /><Card className="p-6"><h1 className="text-xl font-semibold text-ink">Öğrenme Çıktıları</h1><p className="mt-3 text-sm text-red-700">{error instanceof Error ? error.message : 'Öğrenme çıktıları yüklenemedi.'}</p><Button className="mt-5" onClick={() => pageQuery.refetch()}>Tekrar Dene</Button></Card></div>;

  const acceptAi = (result: AcceptResult) => {
    setOutcomeMappings(result.mappings);
    setShares(result.shares);
    const report = () => reportAccepted.mutate({ acceptedCount: result.accepted, changedCount: result.changed });
    if (invalidShareQuestions(result.mappings, result.shares).length > 0) {
      report();
      return;
    }
    saveOutcomeMutation.mutate(buildMappingPayload(result.mappings, result.shares), { onSuccess: report });
  };
  const invalidQuestions = invalidShareQuestions(outcomeMappings, shares);
  const sharesInvalid = invalidQuestions.length > 0;
  const payload = () => buildMappingPayload(outcomeMappings, shares);
  const addOutcome = () => { const value = description.trim(); if (value) createOutcomeMutation.mutate(value, { onSuccess: () => setDescription('') }); };
  const fetchOutcomes = () => {
    setShowOutcomeSet(true);
    void queryClient.invalidateQueries({ queryKey: ['courses', courseId, 'outcome-set'] });
    void pageQuery.refetch();
  };
  const complete = () => completeMutation.mutate({ bookletMappings, outcomeMappings: payload() }, { onSuccess: () => navigate(`/course/${courseId}/exam/${examType}/analysis/${examId}`) });
  const reset = () => { setDescription(''); setBookletMappings(page.bookletMappings); setOutcomeMappings(page.questionMappings); setShares(readShares(page.questionMappings)); };
  return <div className="grid min-w-0 grid-cols-1 gap-7"><StepIndicator steps={wizard.steps} currentStep={wizard.steps.length} /><PendingSuggestionsNotice count={pendingSuggestionCount} /><Card className="p-5 sm:p-6"><fieldset disabled={isLocked} className="contents">{page.isMultipleChoice && page.bookletMappings.length > 0 && <BookletSuggestionPanel examId={examId} page={page} onApplied={applied => setBookletMappings(applied.bookletMappings)} />}<BookletMappingSection page={page} mappings={bookletMappings} onChange={setBookletMappings} onSave={() => saveBookletMutation.mutate(bookletMappings)} saving={saveBookletMutation.isPending} onReverse={code => reverseMutation.mutate(code, { onSuccess: data => setBookletMappings(data.bookletMappings) })} reversing={reverseMutation.isPending} /></fieldset><Notice text={bookletNotice(page, bookletMappings)} /></Card><Card className="p-5 sm:p-6"><h2 className="text-lg font-semibold text-ink">Yeni Öğrenme Çıktısı Ekle</h2><label className="mt-6 grid gap-2 text-sm font-semibold text-ink">Çıktı Açıklaması<textarea value={description} onChange={event => setDescription(event.target.value)} placeholder="ör: Programlama temel kavramlarını anlama ve uygulama" className="min-h-20 resize-y rounded-lg border border-slate-200 px-3 py-3 font-normal outline-none focus:border-brand-500" /></label><div className="mt-4 flex flex-wrap gap-3"><Button onClick={addOutcome} disabled={!description.trim() || createOutcomeMutation.isPending}>Öğrenme Çıktısı Ekle</Button><Button variant="secondary" onClick={fetchOutcomes}>Öğrenme Çıktılarını Getir</Button></div>{showOutcomeSet && <OutcomeSetPanel courseId={courseId} />}</Card>{page.outcomes.length === 0 ? <Notice text="Analiz için en az bir öğrenme çıktısı eklemelisiniz." /> : <Card className="p-5 sm:p-6"><fieldset disabled={isLocked} className="contents"><div className="flex flex-wrap items-center justify-between gap-3"><h2 className="text-lg font-semibold text-ink">Öğrenme Çıktıları - Soru İlişkilendirmesi</h2><Button variant="secondary" onClick={() => saveOutcomeMutation.mutate(payload())} disabled={saveOutcomeMutation.isPending || sharesInvalid}><Save size={16} />Kaydet</Button></div><AiSuggestionPanel examId={examId} courseId={courseId} examType={examType} outcomes={page.outcomes} mappings={outcomeMappings} shares={shares} locked={isLocked} suggestions={aiSuggestions} onSuggestionsChange={setAiSuggestions} onAccept={acceptAi} /><OutcomeMatrix page={page} mappings={outcomeMappings} shares={shares} suggestedPairs={suggestionPairs(aiSuggestions, page.outcomes)} onChange={(nextMappings, nextShares) => { setOutcomeMappings(nextMappings); setShares(nextShares); }} />{sharesInvalid && <p role="alert" className="mt-4 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">Puan paylarının toplamı 100 olmayan sorular: {invalidQuestions.join(', ')}. Sınavı tamamlamak için payları düzeltin.</p>}</fieldset></Card>}<div className="flex flex-wrap items-center justify-between gap-3"><div className="flex items-center gap-3"><Button variant="ghost" onClick={() => navigate(`/course/${courseId}/exam/${examType}/grades?examId=${examId}${wizard.isOpenEnded ? '&mode=open-ended' : ''}`)}>Geri</Button><button type="button" onClick={reset} className="inline-flex items-center gap-2 px-2 py-2 text-sm text-slate-500 hover:text-ink"><RotateCcw size={16} />Sıfırla</button></div><Button data-tour="outcome-save" className="min-h-12 flex-1 sm:max-w-sm" onClick={complete} disabled={(isLocked && !wizard.isCompleted) || completeMutation.isPending || page.outcomes.length === 0 || !hasOutcomeMapping(outcomeMappings) || sharesInvalid || pendingSuggestionCount > 0}>{completeMutation.isPending ? 'Kaydediliyor...' : 'Kaydet ve Analizi Gör'}</Button></div>{error && <p className="rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{error instanceof Error ? error.message : 'Öğrenme çıktıları kaydedilemedi.'}</p>}{completeMutation.isSuccess && <p className="rounded-lg border border-green-100 bg-green-50 p-3 text-sm text-green-700"><Check size={16} className="mr-1 inline" />Sınav tamamlandı.</p>}</div>;
}

function BookletMappingSection({ page, mappings, onChange, onSave, saving, onReverse, reversing }: { page: LearningOutcomePage; mappings: BookletQuestionMapping[]; onChange: (value: BookletQuestionMapping[]) => void; onSave: () => void; saving: boolean; onReverse: (code: string) => void; reversing: boolean }) {
  const questionCount = opticalCount(page);
  if (!page.isMultipleChoice || questionCount === 0) return null;
  const codes = [...new Set(page.bookletMappings.map(item => item.bookletCode))];
  if (codes.length === 0) return null;
  const referenceCode = page.bookletMappings[0]?.referenceBookletCode ?? 'A';
  return <section><div className="flex flex-wrap items-center justify-between gap-3"><h2 className="flex items-center gap-2 text-lg font-semibold text-ink"><BookOpen size={20} />Kitapçık Soru Eşleştirme <span className="text-xs font-normal text-slate-500">(Zorunlu)</span></h2><div className="flex items-center gap-2"><button type="button" onClick={() => onChange(fillAllMappings(page, referenceCode, codes))} className="text-sm text-slate-500 hover:text-ink">Tüm hücreleri doldurun</button><Button variant="secondary" onClick={onSave} disabled={saving}><Save size={16} />{saving ? 'Kaydediliyor...' : 'Kaydet'}</Button></div></div><div className="mt-5 overflow-x-auto rounded-lg border border-slate-100"><div className="min-w-max"><div className="grid" style={{ gridTemplateColumns: `150px repeat(${questionCount}, 72px)` }}><div className="border-b border-slate-200 px-3 py-3 text-sm font-semibold text-brand-700">{referenceCode} Kitapçık</div>{Array.from({ length: questionCount }, (_, index) => <div key={index} className="border-b border-slate-200 px-3 py-3 text-center text-sm font-semibold text-ink">{index + 1}</div>)}{codes.map(code => <BookletRow key={code} code={code} onReverse={onReverse} reversing={reversing} questionCount={questionCount} referenceCode={referenceCode} mappings={mappings} onChange={onChange} />)}</div></div></div></section>;
}

function BookletRow({ code, onReverse, reversing, questionCount, referenceCode, mappings, onChange }: { code: string; onReverse: (code: string) => void; reversing: boolean; questionCount: number; referenceCode: string; mappings: BookletQuestionMapping[]; onChange: (value: BookletQuestionMapping[]) => void }) {
  const values = mappings.find(item => item.bookletCode === code)?.items ?? [];
  return <><div className="px-3 py-3 text-sm font-semibold text-slate-600"><div>{code} Kitapçık</div><button type="button" onClick={() => onReverse(code)} disabled={reversing} className="mt-1 text-xs font-normal text-brand-700 hover:underline disabled:text-slate-400">Ters sıra</button></div>{Array.from({ length: questionCount }, (_, index) => { const referenceQuestionNumber = index + 1; const current = values.find(item => item.referenceQuestionNumber === referenceQuestionNumber)?.bookletQuestionNumber ?? ''; return <div key={referenceQuestionNumber} className="p-2"><select value={current} onChange={event => { const value = Number(event.target.value); const nextItems = values.filter(item => item.referenceQuestionNumber !== referenceQuestionNumber).concat({ referenceQuestionNumber, bookletQuestionNumber: value }).sort((a, b) => a.referenceQuestionNumber - b.referenceQuestionNumber); onChange([...mappings.filter(item => item.bookletCode !== code), { referenceBookletCode: referenceCode, bookletCode: code, items: nextItems }]); }} className="h-9 w-16 rounded-lg border border-slate-200 bg-slate-50 px-1 text-center text-sm"><option value="">–</option>{Array.from({ length: questionCount }, (_, number) => <option key={number + 1} value={number + 1} disabled={values.some(item => item.bookletQuestionNumber === number + 1 && item.referenceQuestionNumber !== referenceQuestionNumber)}>{number + 1}</option>)}</select></div>; })}</>;
}

function fillAllMappings(page: LearningOutcomePage, referenceCode: string, codes: string[]) { return codes.map(code => ({ referenceBookletCode: referenceCode, bookletCode: code, items: Array.from({ length: opticalCount(page) }, (_, index) => ({ referenceQuestionNumber: index + 1, bookletQuestionNumber: index + 1 })) })); }
function opticalCount(page: LearningOutcomePage) { return page.opticalQuestionCount || page.questionCount; }
function hasOutcomeMapping(mappings: LearningOutcomeQuestionMapping[]) { return mappings.some(item => item.questionNumbers.length > 0); }
function bookletNotice(page: LearningOutcomePage, mappings: BookletQuestionMapping[]) { if (!page.isMultipleChoice || opticalCount(page) === 0 || page.bookletMappings.length === 0) return ''; return mappings.some(item => item.items.length !== opticalCount(page)) ? 'Kazanç girişi için önce kitapçık soru eşleştirmesini tamamlayıp kaydedin.' : 'Kitapçık soru eşleştirmeleri kaydedildi.'; }
function Notice({ text }: { text: string }) { return text ? <div className="mt-5 flex items-center gap-2 rounded-lg border border-amber-100 bg-amber-50 p-4 text-sm text-amber-800"><RotateCcw size={16} />{text}</div> : null; }
