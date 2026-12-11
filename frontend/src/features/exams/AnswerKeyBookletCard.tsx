/* Cevap anahtarı ekranında tek kitapçığın optik seçimi, soru cevapları, puanı ve iptal durumunu sunar. */
import { Ban, ChevronDown, FileText, Undo2 } from 'lucide-react';
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import type { OpticalRecord, QuestionCancellationPolicy } from '../../types/api';
import { answerOptions, formatPoint, type BookletQuestionState, type BookletState } from './answerKeyState';

interface BookletCardProps {
  booklet: BookletState;
  bookletIndex: number;
  dynamicScoring: boolean;
  evenPoint: number;
  manualPoints: string[];
  records: OpticalRecord[];
  fillDisabled: boolean;
  fillBlockedReason?: string | null;
  onFillFromPaper: (bookletIndex: number) => void;
  onRecordSelect: (bookletIndex: number, recordId: string) => void;
  onAnswerToggle: (bookletIndex: number, questionIndex: number, answer: string) => void;
  onPointChange: (questionNumber: number, value: string) => void;
  onToggleCancel: (bookletIndex: number, questionIndex: number) => void;
  onPolicyChange: (bookletIndex: number, questionIndex: number, policy: QuestionCancellationPolicy) => void;
}

const policyLabels: Record<QuestionCancellationPolicy, string> = {
  AwardFullPoints: 'Herkese tam puan',
  DeductAndScale: 'Toplamdan düş ve 100’e oranla',
};

export function AnswerKeyBookletCard(props: BookletCardProps) {
  const { booklet, bookletIndex, records, onRecordSelect } = props;
  const [manualEntry, setManualEntry] = useState(false);
  const bookletRecords = records.filter(item => item.isValid && (item.isAnswerKey ? item.bookletType.toUpperCase() === booklet.bookletCode : true));
  return (
    <section className="rounded-xl border border-slate-200 p-4">
      <h2 className="font-semibold text-ink">Kitapçık {booklet.bookletCode}</h2>
      <div className="mt-4 rounded-xl border-2 border-brand-200 bg-brand-50/40 p-4">
        {!manualEntry && (
          <label className="grid gap-1 text-xs font-medium text-slate-600">
            Optikten seç
            <div className="relative">
              <select defaultValue="" onChange={event => onRecordSelect(bookletIndex, event.target.value)} className="min-h-10 w-full appearance-none rounded-lg border border-brand-200 bg-white px-3 pr-10 text-sm">
                <option value="">Satır seçin...</option>
                {bookletRecords.map(record => <option key={record.id} value={record.id}>{recordLabel(record)}</option>)}
              </select>
              <ChevronDown size={16} className="pointer-events-none absolute right-3 top-3 text-slate-500" />
            </div>
          </label>
        )}
        <label className="mt-3 flex items-center gap-2 text-sm font-medium text-ink">
          <input type="checkbox" checked={manualEntry} onChange={event => setManualEntry(event.target.checked)} className="accent-brand-500" />
          Optik dosyası kullanmadan manuel giriş yap
        </label>
        <p className="mt-2 text-xs text-slate-500">Cevap anahtarı veya örnek öğrenci kaydı seçilebilir; kesinleştirme Kaydet ile yapılır.</p>
      </div>
      <Button variant="secondary" data-tour="fill-from-paper" className="mt-3 w-full sm:w-auto" disabled={props.fillDisabled || Boolean(props.fillBlockedReason)} onClick={() => props.onFillFromPaper(bookletIndex)} aria-label={`Kitapçık ${booklet.bookletCode} için sınav kağıdından doldur`}>
        <FileText size={16} />
        Sınav kağıdından doldur
      </Button>
      {props.fillBlockedReason && <p className="mt-2 text-xs text-amber-700">{props.fillBlockedReason}</p>}
      <p className="mt-4 text-sm font-medium text-ink">Sorular ({booklet.questions.length})</p>
      <div className="mt-3 grid gap-3">
        {booklet.questions.map((question, questionIndex) => <QuestionRow key={`${booklet.bookletCode}-${questionIndex}`} {...props} question={question} questionIndex={questionIndex} />)}
      </div>
    </section>
  );
}

function recordLabel(record: OpticalRecord): string {
  if (record.isAnswerKey) return `Cevap Anahtarı ${record.bookletType}`;
  const booklet = record.bookletType ? `${record.bookletType} kitapçığı · ` : '';
  return `${record.studentNumber} - ${record.studentName || 'İsimsiz'} (${booklet}Satır ${record.lineNumber})`;
}

interface QuestionRowProps extends BookletCardProps {
  question: BookletQuestionState;
  questionIndex: number;
}

function QuestionRow({ booklet, bookletIndex, question, questionIndex, dynamicScoring, evenPoint, manualPoints, onAnswerToggle, onPointChange, onToggleCancel, onPolicyChange }: QuestionRowProps) {
  const cancelled = question.status === 'Cancelled';
  const pointValue = manualPoints[question.examQuestionNumber - 1] ?? '';
  return (
    <div className={`rounded-xl border p-3 ${cancelled ? 'border-red-200 bg-red-50/40' : 'border-slate-200'}`}>
      <div className="flex flex-wrap items-center justify-between gap-2 text-sm font-semibold text-ink">
        <span>Soru {question.displayQuestionNumber}{cancelled && <span className="ml-2 rounded-full bg-red-100 px-2 py-0.5 text-xs text-red-700">İptal</span>}</span>
        {dynamicScoring ? (
          <span className="text-slate-500">Puan {formatPoint(evenPoint)}</span>
        ) : (
          <label className="flex items-center gap-2 text-slate-500">
            Puan
            <input type="text" inputMode="decimal" aria-label={`Kitapçık ${booklet.bookletCode} soru ${question.displayQuestionNumber} puanı`} value={pointValue} onChange={event => onPointChange(question.examQuestionNumber, event.target.value)} className="min-h-9 w-20 rounded-lg border border-slate-200 bg-slate-50 px-2 text-sm" />
          </label>
        )}
      </div>
      <div className="mt-3 flex flex-wrap items-center gap-2">
        {answerOptions.map(answer => (
          <button key={answer} type="button" onClick={() => onAnswerToggle(bookletIndex, questionIndex, answer)} aria-pressed={question.acceptedAnswers.includes(answer)} className={`grid h-9 w-9 place-items-center rounded-lg border text-sm font-semibold ${question.acceptedAnswers.includes(answer) ? 'border-brand-500 bg-brand-500 text-slate-900' : 'border-slate-200 bg-white text-slate-600 hover:border-brand-400'}`}>{answer}</button>
        ))}
        <button type="button" onClick={() => onToggleCancel(bookletIndex, questionIndex)} aria-label={`Kitapçık ${booklet.bookletCode} soru ${question.displayQuestionNumber} ${cancelled ? 'iptalini kaldır' : 'iptal et'}`} className="ml-auto inline-flex items-center gap-1 rounded-lg px-2 py-1 text-xs font-medium text-red-700 hover:bg-red-50">
          {cancelled ? <Undo2 size={14} /> : <Ban size={14} />}
          {cancelled ? 'İptali Kaldır' : 'İptal et'}
        </button>
      </div>
      {cancelled && (
        <label className="mt-3 grid gap-1 text-xs font-medium text-slate-600">
          İptal politikası
          <select value={question.cancellationPolicy} onChange={event => onPolicyChange(bookletIndex, questionIndex, event.target.value as QuestionCancellationPolicy)} className="min-h-9 rounded-lg border border-slate-200 bg-white px-2 text-sm">
            {(Object.keys(policyLabels) as QuestionCancellationPolicy[]).map(policy => <option key={policy} value={policy}>{policyLabels[policy]}</option>)}
          </select>
          <span className="font-normal text-slate-500">İptal edilen soruda birden fazla şık doğru kabul edilebilir.</span>
        </label>
      )}
    </div>
  );
}
