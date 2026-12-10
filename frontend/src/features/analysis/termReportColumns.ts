// Dönem raporunun bileşen sütunlarını ve ortalamalarını plandaki bileşen listesinden üretir.
import type { ExamType, TermAnalysisSummary, TermComponent, TermGroupInfo, TermStudent } from '../../types/api';
import { formatWeight } from '../courses/assessmentPlan';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';
import { formatNumber } from './formatNumber';

export interface TermColumn {
  header: string;
  tooltip?: string;
  value: (student: TermStudent) => number | null;
}

export const EFFECTIVE_EXAM_TOOLTIP = 'Dönem notunda kullanılan sınav notu: bütünlemeye girdiyse bütünleme, girmediyse final.';

const SCORE_OF: Record<ExamType, (student: TermStudent) => number | null> = {
  Midterm: student => student.midtermScore,
  Final: student => student.finalScore,
  MakeUp: student => student.makeUpScore,
  Project: student => student.projectScore ?? null,
  Homework: student => student.homeworkScore ?? null,
  Practice: student => student.practiceScore ?? null,
  Quiz: student => student.quizScore ?? null,
};

export function buildTermColumns(components: TermComponent[]): TermColumn[] {
  return components.flatMap(item => {
    const column = { header: `${EXAM_TYPE_LABELS[item.component]} (${formatWeight(item.weight)})`, value: SCORE_OF[item.component] };
    if (item.component !== 'Final') return [column];
    return [
      column,
      { header: 'Büt.', value: SCORE_OF.MakeUp },
      { header: 'Geçerli Sınav', tooltip: EFFECTIVE_EXAM_TOOLTIP, value: (student: TermStudent) => student.effectiveExamScore },
    ];
  });
}

export function buildGroupColumns(groups: TermGroupInfo | null | undefined): TermColumn[] {
  if (!groups) return [];
  return [
    { header: `Vize Grubu (%${groups.midtermGroupWeight})`, value: student => student.midtermGroupScore ?? null },
    { header: `Final Grubu (%${groups.finalGroupWeight})`, value: student => student.finalGroupScore ?? null },
  ];
}

export function componentAverages(components: TermComponent[], summary: TermAnalysisSummary): Array<{ label: string; value: number | null }> {
  return components.flatMap(item => {
    if (item.component !== 'Final') return [{ label: EXAM_TYPE_LABELS[item.component], value: item.average }];
    return [
      { label: EXAM_TYPE_LABELS.Final, value: summary.finalAverage },
      { label: 'Büt.', value: summary.makeUpAverage },
    ];
  });
}

export function formatScore(value: number | null): string {
  return formatNumber(value, '-');
}
