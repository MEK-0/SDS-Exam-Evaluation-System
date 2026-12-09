// Değerlendirme planının bileşen alanlarını, seçenek etiketlerini ve toplam hesabını tanımlar.
import type { AssessmentGroup, AssessmentGroups, AssessmentGroupsInput, AssessmentPlanWeights, ComponentCombineRule, ExamType, PlanMakeUpRule } from '../../types/api';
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

export const GROUP_LABELS: Record<AssessmentGroup, string> = { Midterm: 'Vize', Final: 'Final' };

export const OTHER_COMPONENTS: ExamType[] = ['Project', 'Homework', 'Practice', 'Quiz'];

export interface GroupDraftMember { component: ExamType; group: AssessmentGroup; weight: string; }

export interface GroupDraft {
  midtermGroupWeight: string;
  finalGroupWeight: string;
  midtermExamWeight: string;
  finalExamWeight: string;
  members: GroupDraftMember[];
}

export function toGroupDraft(plan: { midtermWeight: number; finalWeight: number; groups?: AssessmentGroups | null }): GroupDraft {
  const groups = plan.groups;
  if (!groups) {
    return {
      midtermGroupWeight: String(plan.midtermWeight),
      finalGroupWeight: String(plan.finalWeight),
      midtermExamWeight: '100',
      finalExamWeight: '100',
      members: [],
    };
  }
  const exam = (type: ExamType) => String(groups.members.find(item => item.component === type)?.weight ?? 0);
  return {
    midtermGroupWeight: String(groups.midtermGroupWeight),
    finalGroupWeight: String(groups.finalGroupWeight),
    midtermExamWeight: exam('Midterm'),
    finalExamWeight: exam('Final'),
    members: groups.members
      .filter(item => OTHER_COMPONENTS.includes(item.component))
      .map(item => ({ component: item.component, group: item.group, weight: String(item.weight) })),
  };
}

export function isWholeWeight(value: string): boolean {
  const number = Number(value);
  return value.trim() !== '' && Number.isInteger(number) && number >= 0 && number <= 100;
}

export function groupWeightOf(draft: GroupDraft, group: AssessmentGroup): number {
  return Number(group === 'Midterm' ? draft.midtermGroupWeight : draft.finalGroupWeight) || 0;
}

export function innerTotal(draft: GroupDraft, group: AssessmentGroup): number {
  const exam = Number(group === 'Midterm' ? draft.midtermExamWeight : draft.finalExamWeight) || 0;
  return draft.members.filter(item => item.group === group).reduce((sum, item) => sum + (Number(item.weight) || 0), exam);
}

export function effectivePercent(draft: GroupDraft, group: AssessmentGroup, weight: string): number {
  return (groupWeightOf(draft, group) * (Number(weight) || 0)) / 100;
}

export function groupDraftErrors(draft: GroupDraft): string[] {
  const errors: string[] = [];
  const numbers = [draft.midtermGroupWeight, draft.finalGroupWeight, draft.midtermExamWeight, draft.finalExamWeight, ...draft.members.map(item => item.weight)];
  if (!numbers.every(isWholeWeight)) errors.push('Tüm yüzdeler 0 ile 100 arasında tam sayı olmalıdır.');
  if (groupWeightOf(draft, 'Midterm') + groupWeightOf(draft, 'Final') !== 100) errors.push('Vize ve Final grup yüzdelerinin toplamı tam 100 olmalıdır.');
  (['Midterm', 'Final'] as const).forEach(group => {
    if (groupWeightOf(draft, group) > 0 && innerTotal(draft, group) !== 100) errors.push(`${GROUP_LABELS[group]} grubunun grup içi toplamı 100 olmalıdır.`);
  });
  return errors;
}

export function toGroupsInput(draft: GroupDraft): AssessmentGroupsInput {
  return {
    midtermGroupWeight: Number(draft.midtermGroupWeight),
    finalGroupWeight: Number(draft.finalGroupWeight),
    midtermExamWeight: Number(draft.midtermExamWeight),
    finalExamWeight: Number(draft.finalExamWeight),
    components: draft.members.map(item => ({ component: item.component, group: item.group, weight: Number(item.weight) })),
  };
}

export function groupOfComponent(groups: AssessmentGroups | null | undefined, type: ExamType): { group: AssessmentGroup; weight: number } | null {
  const member = groups?.members.find(item => item.component === type);
  return member && groups && (member.group === 'Midterm' ? groups.midtermGroupWeight : groups.finalGroupWeight) > 0
    ? { group: member.group, weight: member.weight }
    : null;
}

export function groupNoteOf(groups: AssessmentGroups | null | undefined, type: ExamType): string | null {
  if (!OTHER_COMPONENTS.includes(type)) return null;
  const placement = groupOfComponent(groups, type);
  return placement ? `${GROUP_LABELS[placement.group]} grubunda %${placement.weight}` : null;
}
