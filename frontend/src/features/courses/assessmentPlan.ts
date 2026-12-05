// Değerlendirme planının bileşen alanlarını, seçenek etiketlerini ve toplam hesabını tanımlar.
import type { AssessmentPlanWeights, ComponentCombineRule, ExamType, PlanMakeUpRule } from '../../types/api';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';

export const PLAN_COMPONENTS: ReadonlyArray<{ type: ExamType; key: keyof AssessmentPlanWeights }> = [
  { type: 'Midterm', key: 'midtermWeight' },
  { type: 'Final', key: 'finalWeight' },
  { type: 'Project', key: 'projectWeight' },
  { type: 'Homework', key: 'homeworkWeight' },
  { type: 'Practice', key: 'practiceWeight' },
  { type: 'Quiz', key: 'quizWeight' },
];

export const PLAN_MAKE_UP_RULE_LABELS: Record<PlanMakeUpRule, string> = {
  FacultyRule: 'Fakülte kuralı',
  ReplacesFinal: 'Doğrudan yerine geçer',
  OnlyIfHigher: 'Yalnız lehineyse',
};

export const COMBINE_RULE_LABELS: Record<ComponentCombineRule, string> = {
  Average: 'Eşit ağırlıklı ortalama',
  Latest: 'En son tamamlanan sınav',
};

export const PLAN_REASON_REQUIRED_MESSAGE = 'Değerlendirme planı değişikliği için gerekçe girilmelidir.';

const DEFAULT_TERM_HINT = 'Vize ile final ya da bütünleme tamamlandığında açılır.';

export type WeightDraft = Record<keyof AssessmentPlanWeights, string>;

export function toWeightDraft(weights: AssessmentPlanWeights): WeightDraft {
  return {
    midtermWeight: String(weights.midtermWeight),
    finalWeight: String(weights.finalWeight),
    projectWeight: String(weights.projectWeight),
    homeworkWeight: String(weights.homeworkWeight),
    practiceWeight: String(weights.practiceWeight),
    quizWeight: String(weights.quizWeight),
  };
}

export function toWeights(draft: WeightDraft): AssessmentPlanWeights {
  return {
    midtermWeight: Number(draft.midtermWeight),
    finalWeight: Number(draft.finalWeight),
    projectWeight: Number(draft.projectWeight),
    homeworkWeight: Number(draft.homeworkWeight),
    practiceWeight: Number(draft.practiceWeight),
    quizWeight: Number(draft.quizWeight),
  };
}

export function isValidWeight(value: string): boolean {
  const number = Number(value);
  const hundredths = number * 100;
  return Number.isFinite(number) && number >= 0 && number <= 100 && Math.abs(hundredths - Math.round(hundredths)) < 1e-6;
}

export function totalWeight(weights: AssessmentPlanWeights): number {
  return PLAN_COMPONENTS.reduce((sum, item) => sum + Math.round((weights[item.key] || 0) * 100), 0) / 100;
}

export function formatWeight(value: number): string {
  return `%${value.toLocaleString('tr-TR', { maximumFractionDigits: 2 })}`;
}

export function termEvaluationHint(plan: AssessmentPlanWeights | undefined): string {
  if (!plan) return DEFAULT_TERM_HINT;
  const weighted = PLAN_COMPONENTS.filter(item => plan[item.key] > 0).map(item => item.type);
  const isDefaultSet = weighted.length === 2 && weighted.includes('Midterm') && weighted.includes('Final');
  if (isDefaultSet) return DEFAULT_TERM_HINT;
  const names = weighted.map(type => {
    if (type === 'Final') return 'Final ya da Bütünleme';
    if (type === 'Project') return 'Proje (sınavı ya da proje notu)';
    return EXAM_TYPE_LABELS[type];
  });
  return `Şu bileşenler tamamlandığında açılır: ${names.join(', ')}.`;
}
