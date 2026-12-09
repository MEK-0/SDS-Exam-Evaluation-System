// Değerlendirme planını Vize ve Final grubu kartlarıyla (grup yüzdesi, grup içi bileşenler, etkin ağırlık önizlemesi) düzenletir.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import type { AssessmentGroup, ExamType } from '../../types/api';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';
import {
  GROUP_LABELS,
  OTHER_COMPONENTS,
  effectivePercent,
  formatWeight,
  groupWeightOf,
  innerTotal,
  isWholeWeight,
  type GroupDraft,
} from './assessmentPlan';

const INPUT = 'h-10 w-24 rounded-md border border-slate-300 bg-white px-3 text-sm outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100 disabled:bg-slate-50 disabled:text-slate-500';

interface GroupedPlanFormProps {
  draft: GroupDraft;
  readOnly: boolean;
  onChange: (draft: GroupDraft) => void;
}

export function GroupedPlanForm({ draft, readOnly, onChange }: GroupedPlanFormProps) {
  const used = draft.members.map(item => item.component);
  const available = OTHER_COMPONENTS.filter(type => !used.includes(type));
  return (
    <div className="grid gap-4 lg:grid-cols-2">
      {(['Midterm', 'Final'] as const).map(group => (
        <GroupCard key={group} group={group} draft={draft} readOnly={readOnly} available={available} onChange={onChange} />
      ))}
    </div>
  );
}

interface GroupCardProps {
  group: AssessmentGroup;
  draft: GroupDraft;
  readOnly: boolean;
  available: ExamType[];
  onChange: (draft: GroupDraft) => void;
}

function EffectivePreview({ draft, group, type, weight }: { draft: GroupDraft; group: AssessmentGroup; type: ExamType; weight: string }) {
  return (
    <p className="text-xs text-slate-500">
      {EXAM_TYPE_LABELS[type]}: dönem notunun {formatWeight(effectivePercent(draft, group, weight))}&apos;i
    </p>
  );
}

function GroupCard({ group, draft, readOnly, available, onChange }: GroupCardProps) {
  const [toAdd, setToAdd] = useState<ExamType | ''>('');
  const label = GROUP_LABELS[group];
  const examKey = group === 'Midterm' ? 'midtermExamWeight' : 'finalExamWeight';
  const groupKey = group === 'Midterm' ? 'midtermGroupWeight' : 'finalGroupWeight';
  const groupWeight = groupWeightOf(draft, group);
  const total = innerTotal(draft, group);
  const members = draft.members.filter(item => item.group === group);
  const selected = (toAdd && available.includes(toAdd) ? toAdd : available[0] ?? '') as ExamType | '';
  const innerOk = groupWeight === 0 || (total === 100 && isWholeWeight(draft[examKey]));

  const setMemberWeight = (component: ExamType, weight: string) => {
    onChange({ ...draft, members: draft.members.map(item => (item.component === component ? { ...item, weight } : item)) });
  };

  return (
    <section aria-label={`${label} grubu`} className="rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h3 className="text-base font-semibold text-ink">{label} ({formatWeight(groupWeight)})</h3>
        <label className="flex items-center gap-2 text-sm text-slate-700">
          {label} grubu yüzdesi
          <input
            type="number"
            min={0}
            max={100}
            step={1}
            className={INPUT}
            value={draft[groupKey]}
            disabled={readOnly}
            onChange={event => onChange({ ...draft, [groupKey]: event.target.value })}
          />
        </label>
      </div>
      <div className="mt-4 grid gap-3">
        <div className="grid gap-1">
          <label className="flex items-center justify-between gap-2 text-sm text-slate-700">
            {label} sınavı
            <input
              type="number"
              aria-label={`${label} sınavı alt yüzdesi`}
              min={0}
              max={100}
              step={1}
              className={INPUT}
              value={draft[examKey]}
              disabled={readOnly}
              onChange={event => onChange({ ...draft, [examKey]: event.target.value })}
            />
          </label>
          <EffectivePreview draft={draft} group={group} type={group === 'Midterm' ? 'Midterm' : 'Final'} weight={draft[examKey]} />
        </div>
        {members.map(member => (
          <div key={member.component} className="grid gap-1">
            <div className="flex items-center justify-between gap-2 text-sm text-slate-700">
              <span>{EXAM_TYPE_LABELS[member.component]}</span>
              <span className="flex items-center gap-2">
                <input
                  type="number"
                  aria-label={`${EXAM_TYPE_LABELS[member.component]} alt yüzdesi`}
                  min={0}
                  max={100}
                  step={1}
                  className={INPUT}
                  value={member.weight}
                  disabled={readOnly}
                  onChange={event => setMemberWeight(member.component, event.target.value)}
                />
                {!readOnly ? (
                  <Button
                    type="button"
                    variant="ghost"
                    aria-label={`${EXAM_TYPE_LABELS[member.component]} bileşenini kaldır`}
                    onClick={() => onChange({ ...draft, members: draft.members.filter(item => item.component !== member.component) })}
                  >
                    Kaldır
                  </Button>
                ) : null}
              </span>
            </div>
            <EffectivePreview draft={draft} group={group} type={member.component} weight={member.weight} />
          </div>
        ))}
      </div>
      {!readOnly && available.length > 0 ? (
        <div className="mt-4 flex flex-wrap items-center gap-2">
          <select
            aria-label={`${label} grubuna eklenecek bileşen`}
            className="h-10 rounded-md border border-slate-300 bg-white px-2 text-sm"
            value={selected}
            onChange={event => setToAdd(event.target.value as ExamType)}
          >
            {available.map(type => <option key={type} value={type}>{EXAM_TYPE_LABELS[type]}</option>)}
          </select>
          <Button
            type="button"
            variant="secondary"
            disabled={selected === ''}
            onClick={() => selected && onChange({ ...draft, members: [...draft.members, { component: selected, group, weight: '0' }] })}
          >
            + Bileşen ekle
          </Button>
        </div>
      ) : null}
      <p aria-live="polite" className={`mt-3 text-sm font-semibold ${innerOk ? 'text-green-600' : 'text-red-600'}`}>
        {groupWeight === 0 ? 'Bu grubun yüzdesi 0: grup içi toplam aranmaz.' : `${label} grup içi toplam: ${total}`}
      </p>
      {innerOk ? null : <p className="mt-1 text-sm text-red-600">{label} grubunun grup içi toplamı 100 olmalıdır.</p>}
    </section>
  );
}
