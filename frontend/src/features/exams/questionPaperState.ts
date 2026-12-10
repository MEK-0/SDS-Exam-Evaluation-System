// Soru dosyası önizlemesinin düzenlenebilir durumunu, onay gövdesini ve cevap anahtarına aktarımı hesaplar.
import type { ApprovedQuestion, ParsedPaperQuestion, QuestionPaperApproval, QuestionPaperParseSource } from '../../types/api';
import { answerOptions, type BookletState } from './answerKeyState';

export const maximumPaperSize = 10 * 1024 * 1024;

export interface PaperOptionDraft {
  label: string;
  text: string;
}

export interface PaperQuestionDraft {
  number: number;
  text: string;
  options: PaperOptionDraft[];
  answer: string;
  points: string;
}

export function describeSource(source: QuestionPaperParseSource, aiModel: string | null): string {
  if (source === 'Ai') return `Yapay zekâ (model: ${aiModel ?? '-'})`;
  if (source === 'ManuallyEdited') return aiModel ? `Elle düzeltilmiş (yapay zekâ taslağı, model: ${aiModel})` : 'Elle düzeltilmiş';
  return 'Kural tabanlı ayrıştırma';
}

export function describeFileError(file: File): string | null {
  const name = file.name.toLowerCase();
  if (!name.endsWith('.pdf') && !name.endsWith('.docx')) return 'Sınav kağıdı yalnızca .pdf veya .docx uzantılı olabilir.';
  return file.size > maximumPaperSize ? 'Sınav kağıdı boyutu 10 MB sınırını aşamaz.' : null;
}

export function toDrafts(parsed: ParsedPaperQuestion[], approved: ApprovedQuestion[] | null): PaperQuestionDraft[] {
  const source: ApprovedQuestion[] = approved ?? parsed;
  return source.map(question => ({
    number: question.number,
    text: question.text ?? '',
    options: question.options.map(option => ({ label: option.label, text: option.text ?? '' })),
    answer: question.answer ?? '',
    points: question.points === null ? '' : String(question.points),
  }));
}

function parsePaperPoints(value: string): number | null {
  return value.trim() === '' ? null : Number(value.trim().replace(',', '.'));
}

export function describeDraftError(drafts: PaperQuestionDraft[]): string | null {
  const invalid = drafts.find(draft => {
    const points = parsePaperPoints(draft.points);
    return points !== null && (!Number.isFinite(points) || points < 0 || points > 1000);
  });
  return invalid ? `${invalid.number}. sorunun puanı 0 ile 1000 arasında bir sayı olmalı ya da boş bırakılmalıdır.` : null;
}

export function toApprovedQuestions(drafts: PaperQuestionDraft[]): ApprovedQuestion[] {
  return drafts.map(draft => ({
    number: draft.number,
    text: draft.text.trim() || null,
    options: draft.options.map(option => ({ label: option.label, text: option.text.trim() || null })),
    answer: draft.answer || null,
    points: parsePaperPoints(draft.points),
  }));
}

export function applyPaperAnswers(booklet: BookletState, questions: ApprovedQuestion[]): BookletState {
  return {
    ...booklet,
    questions: booklet.questions.map(question => {
      const source = questions.find(item => item.number === question.displayQuestionNumber);
      if (!source) return question;
      const answer = source.answer;
      return { ...question, acceptedAnswers: answer && answerOptions.includes(answer) ? [answer] : [] };
    }),
  };
}

export function applyPaperPoints(points: string[], booklet: BookletState, questions: ApprovedQuestion[]): string[] {
  const next = [...points];
  booklet.questions.forEach(question => {
    const source = questions.find(item => item.number === question.displayQuestionNumber);
    if (source && source.points !== null) next[question.examQuestionNumber - 1] = String(source.points);
  });
  return next;
}

export function describePaperFill(
  booklet: BookletState,
  approval: QuestionPaperApproval,
  options: { dynamicScoring: boolean; mixed: boolean },
): string[] {
  const numbers = booklet.questions.map(question => question.displayQuestionNumber).sort((left, right) => left - right);
  const find = (number: number) => approval.questions.find(item => item.number === number);
  const filled = numbers.filter(number => find(number)?.answer);
  const empty = numbers.filter(number => find(number) && !find(number)?.answer);
  const missing = numbers.filter(number => !find(number));
  const extra = approval.questions.filter(item => !numbers.includes(item.number)).map(item => item.number);
  const messages = [
    `Kitapçık ${booklet.bookletCode}: sınav kağıdının ${approval.versionNo}. sürümünden ${filled.length} cevap dolduruldu. Kaydet düğmesine basmadan cevap anahtarı değişmez.`,
  ];
  if (empty.length > 0) messages.push(`Cevabı boş bırakılan sorular: ${empty.join(', ')}.`);
  if (missing.length > 0) messages.push(`Sınav kağıdında bulunmadığı için değiştirilmeyen sorular: ${missing.join(', ')}.`);
  if (extra.length > 0) messages.push(`Kitapçıkta karşılığı olmadığı için aktarılmayan sorular: ${extra.join(', ')}.`);
  if (options.dynamicScoring) {
    messages.push('Puanlar dinamik dağıtıldığı için soru puanları aktarılmadı.');
  } else {
    const withoutPoints = numbers.filter(number => find(number) && find(number)?.points === null);
    if (withoutPoints.length > 0) messages.push(`Puanı olmadığı için puanı değiştirilmeyen sorular: ${withoutPoints.join(', ')}.`);
  }
  if (options.mixed) {
    messages.push('Karma sınavda yalnız optik bölüm dolduruldu; açık uçlu soruların puanları aktarılmadı, elle kontrol edin.');
  }
  return messages;
}
