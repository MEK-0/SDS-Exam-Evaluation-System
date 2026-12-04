/* Cevap anahtarı ekranının durum tiplerini, puan doğrulamasını ve istek gövdesi üretimini içerir. */
import type { AnswerKey, ExamQuestionStatus, QuestionCancellationPolicy, UpdateAnswerKeyInput } from '../../types/api';

export interface BookletQuestionState {
  examQuestionNumber: number;
  displayQuestionNumber: number;
  acceptedAnswers: string[];
  status: ExamQuestionStatus;
  cancellationPolicy: QuestionCancellationPolicy;
}

export interface BookletState {
  bookletCode: string;
  questions: BookletQuestionState[];
}

export const answerOptions = ['A', 'B', 'C', 'D', 'E'];
export const maximumBookletCount = 26;
const pointTolerance = 0.0001;

export function parsePoint(value: string): number {
  return Number(value.replace(',', '.'));
}

export function evenPoints(maximumScore: number, questionCount: number): number[] {
  if (questionCount <= 0 || !Number.isFinite(maximumScore)) return [];
  return Array.from({ length: questionCount }, () => maximumScore / questionCount);
}

export function sumManualPoints(points: string[]): number {
  return points.reduce((total, value) => total + parsePoint(value), 0);
}

export function manualPointsError(points: string[], maximumScore: number): string | null {
  if (points.some(value => value.trim() === '' || !Number.isFinite(parsePoint(value)) || parsePoint(value) < 0)) {
    return 'Her sorunun puanı sıfır veya pozitif bir sayı olmalıdır.';
  }
  const total = sumManualPoints(points);
  if (Math.abs(total - maximumScore) > pointTolerance) {
    return `Soru puanlarının toplamı (${formatPoint(total)}) maksimum puana (${formatPoint(maximumScore)}) eşit olmalıdır.`;
  }
  return null;
}

export function formatPoint(value: number): string {
  return value.toLocaleString('tr-TR', { maximumFractionDigits: 4 });
}

export function createBooklets(questionCount: number, bookletCount: number, existing: BookletState[]): BookletState[] {
  return Array.from({ length: bookletCount }, (_, index) => {
    const code = String.fromCharCode(65 + index);
    const previous = existing.find(item => item.bookletCode === code);
    const questions = Array.from({ length: questionCount }, (_, questionIndex): BookletQuestionState => {
      const old = previous?.questions[questionIndex];
      return {
        examQuestionNumber: questionIndex + 1,
        displayQuestionNumber: questionIndex + 1,
        acceptedAnswers: old?.acceptedAnswers ?? [],
        status: old?.status ?? 'Active',
        cancellationPolicy: old?.cancellationPolicy ?? 'AwardFullPoints',
      };
    });
    return { bookletCode: code, questions };
  });
}

export function bookletsFromKey(key: AnswerKey): BookletState[] {
  return key.booklets.map(booklet => ({
    bookletCode: booklet.bookletCode,
    questions: booklet.questions.map(question => ({
      examQuestionNumber: question.examQuestionNumber,
      displayQuestionNumber: question.displayQuestionNumber,
      acceptedAnswers: question.acceptedAnswers,
      status: question.status,
      cancellationPolicy: question.cancellationPolicy,
    })),
  }));
}

export function pointsFromKey(key: AnswerKey): string[] {
  const byNumber = new Map(key.questions.map(question => [question.canonicalQuestionNumber, question.points]));
  return Array.from({ length: key.questionCount }, (_, index) => String(byNumber.get(index + 1) ?? key.maximumScore / key.questionCount));
}

export function resizePoints(points: string[], questionCount: number, maximumScore: number): string[] {
  const fallback = questionCount > 0 && Number.isFinite(maximumScore) ? String(maximumScore / questionCount) : '0';
  return Array.from({ length: questionCount }, (_, index) => points[index] ?? fallback);
}

interface BuildInputOptions {
  maximumScore: number;
  questionCount: number;
  dynamicScoring: boolean;
  allowMultipleAnswers: boolean;
  manualPoints: string[];
  booklets: BookletState[];
  openPoints?: string[];
  confirmScoreReset?: boolean;
}

export function buildAnswerKeyInput(options: BuildInputOptions): UpdateAnswerKeyInput {
  const { maximumScore, questionCount, dynamicScoring, allowMultipleAnswers, manualPoints, booklets } = options;
  const { openPoints, confirmScoreReset } = options;
  const mixed = openPoints !== undefined;
  const openTotal = mixed ? openPoints.reduce((total, value) => total + parsePoint(value), 0) : 0;
  const even = (maximumScore - openTotal) / questionCount;
  return {
    maximumScore,
    questionCount,
    dynamicScoring,
    allowMultipleAnswers,
    cancelledQuestionPolicy: 'ExcludeFromTotal',
    questions: Array.from({ length: questionCount }, (_, index) => ({
      canonicalQuestionNumber: index + 1,
      points: dynamicScoring ? even : parsePoint(manualPoints[index] ?? '0'),
      status: 'Active',
      ...(dynamicScoring || mixed ? {} : { source: 'Manual' as const }),
    })),
    booklets: booklets.map(booklet => ({
      bookletCode: booklet.bookletCode,
      questions: booklet.questions.map(question => ({
        examQuestionNumber: question.examQuestionNumber,
        displayQuestionNumber: question.displayQuestionNumber,
        acceptedAnswers: question.acceptedAnswers,
        status: question.status,
        cancellationPolicy: question.cancellationPolicy,
      })),
    })),
    ...(mixed ? { manualQuestions: openPoints.map(value => ({ points: parsePoint(value) })) } : {}),
    ...(confirmScoreReset ? { confirmScoreReset: true } : {}),
  };
}
