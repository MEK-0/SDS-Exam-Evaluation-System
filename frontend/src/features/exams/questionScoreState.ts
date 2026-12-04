// Soru puanı girişinde ayrıştırma, eşit dağıtım, değişen hücre tespiti ve doğrulama hesaplarını içerir.
import type { QuestionMaximum, QuestionScoreInput, StudentScoreRow } from '../../types/api';

export type ScoreDrafts = Record<string, Record<number, string>>;

export function parseScore(text: string): number | null {
  const trimmed = text.trim();
  return trimmed === '' ? null : Number(trimmed.replace(',', '.'));
}

export function distributeEqually(maximumScore: number, questionCount: number): number[] {
  if (!Number.isFinite(maximumScore) || maximumScore <= 0 || !Number.isInteger(questionCount) || questionCount <= 0) return [];
  const totalHundredths = Math.round(maximumScore * 100);
  const share = Math.floor(totalHundredths / questionCount);
  const last = totalHundredths - share * (questionCount - 1);
  return Array.from({ length: questionCount }, (_, index) => (index === questionCount - 1 ? last : share) / 100);
}

export function sumPoints(points: string[]): number {
  const hundredths = points.reduce((total, value) => {
    const parsed = parseScore(value);
    return parsed === null || !Number.isFinite(parsed) ? total : total + Math.round(parsed * 100);
  }, 0);
  return hundredths / 100;
}

export function storedScore(row: StudentScoreRow, questionNumber: number): number | null {
  return row.scores.find(item => item.questionNumber === questionNumber)?.points ?? null;
}

export function changedScores(row: StudentScoreRow, drafts: ScoreDrafts): QuestionScoreInput[] {
  return Object.entries(drafts[row.importedStudentId] ?? {})
    .map(([questionNumber, text]) => ({ questionNumber: Number(questionNumber), points: parseScore(text) }))
    .filter(item => item.points !== storedScore(row, item.questionNumber));
}

export function isInvalidScore(text: string, question: QuestionMaximum): boolean {
  const value = parseScore(text);
  return value !== null && (!Number.isFinite(value) || value < 0 || value > question.maximumPoints);
}
