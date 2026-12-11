// Ders sayfasında sürümlü değerlendirme planını gösterir; yetkili kullanıcıya gerekçeli yeni sürüm kaydı sunar.
import { useState, type FormEvent } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { ReasonField, validateReason } from '../../components/ui/ReasonField';
import { Select } from '../../components/ui/Select';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAssessmentPlan, useSaveAssessmentPlan } from '../../hooks/useCourses';
import type { AssessmentPlan, ComponentCombineRule, PlanMakeUpRule, SaveAssessmentPlanInput } from '../../types/api';
import { MAKE_UP_POLICY_LABELS } from '../admin/gradingPolicy';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';
import { AssessmentPlanHistory } from './AssessmentPlanHistory';
import { GroupedPlanForm } from './GroupedPlanForm';
import {
  COMBINE_RULE_LABELS,
  PLAN_COMPONENTS,
  PLAN_MAKE_UP_RULE_LABELS,
  PLAN_REASON_REQUIRED_MESSAGE,
  formatWeight,
  groupDraftErrors,
  toGroupDraft,
  toGroupsInput,
  type GroupDraft,
} from './assessmentPlan';

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'İşlem sırasında hata oluştu.';
}

export function AssessmentPlanPanel({ courseId }: { courseId: string }) {
  const plan = useAssessmentPlan(courseId);
  const save = useSaveAssessmentPlan(courseId);

  if (plan.isLoading) return <LoadingState label="Değerlendirme planı yükleniyor..." />;
  if (plan.isError || !plan.data) {
    return (
      <Card className="p-6">
        <EmptyState title="Değerlendirme planı yüklenemedi" description={errorMessage(plan.error)} />
        <div className="flex justify-center pb-4">
          <Button variant="secondary" onClick={() => void plan.refetch()}>Tekrar Dene</Button>
        </div>
      </Card>
    );
  }

  return (
    <Card tourId="assessment-plan" className="min-w-0 p-6">
      <h2 className="text-lg font-semibold text-ink">Değerlendirme Planı</h2>
      <p className="mt-1 text-sm text-slate-500">
        {plan.data.isDefault
          ? 'Kayıtlı ders planı yok; fakülte not kuralındaki ağırlıklar kullanılıyor.'
          : `Geçerli sürüm: ${plan.data.versionNo}`}
      </p>
      {plan.data.isLocked ? (
        <p role="status" className="mt-3 rounded-lg border border-amber-100 bg-amber-50 p-3 text-sm text-amber-800">
          Dersin dönemi kapalı ya da arşivlenmiş: plan değiştirilemez, sabitlenmiş dönem sonuçları değişmez.
        </p>
      ) : !plan.data.canEdit ? (
        <p className="mt-3 text-sm text-slate-500">Planı yalnız dersin Sorumlusu değiştirebilir.</p>
      ) : null}
      <PlanForm
        key={plan.data.versionId ?? 'default'}
        plan={plan.data}
        isSaving={save.isPending}
        onSave={(input, onSaved) => save.mutate(input, { onSuccess: onSaved })}
      />
      {save.isSuccess ? <p role="status" className="mt-3 text-sm text-green-600">Değerlendirme planı kaydedildi.</p> : null}
      {save.isError ? <p role="alert" className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700">{errorMessage(save.error)}</p> : null}
      <ul className="mt-5 grid list-disc gap-1 pl-5 text-xs text-slate-500">
        <li>Devamsız kalınan sınav dönem notunda 0 sayılır; hiçbir sınava girmeyen öğrenci 0 alır.</li>
        <li>Ağırlığı olan bir bileşenin sınavı tamamlanmamışsa ya da notu girilmemişse öğrenci için "Eksik veri" görünür.</li>
        <li>Bütünlemenin ayrı ağırlığı yoktur. Proje sınavı yoksa Excel ile yüklenen en güncel proje notu kullanılır.</li>
      </ul>
      <AssessmentPlanHistory versions={plan.data.versions} />
    </Card>
  );
}

interface PlanFormProps {
  plan: AssessmentPlan;
  isSaving: boolean;
  onSave: (input: SaveAssessmentPlanInput, onSaved: () => void) => void;
}

function LegacyPlanSummary({ plan }: { plan: AssessmentPlan }) {
  return (
    <div className="rounded-xl border border-slate-200 bg-slate-50 p-4">
      <p className="text-sm font-semibold text-ink">Eski plan (grupsuz)</p>
      <p className="mt-1 text-sm text-slate-600">
        {PLAN_COMPONENTS.filter(item => plan[item.key] > 0)
          .map(item => `${EXAM_TYPE_LABELS[item.type]} ${formatWeight(plan[item.key])}`)
          .join(' · ')}
      </p>
      <p className="mt-1 text-xs text-slate-500">Bu sürüm salt okunurdur; yeni kayıtlar vize/final grup yapısıyla yapılır.</p>
    </div>
  );
}

function PlanForm({ plan, isSaving, onSave }: PlanFormProps) {
  const [draft, setDraft] = useState<GroupDraft>(() => toGroupDraft(plan));
  const [makeUpRule, setMakeUpRule] = useState<PlanMakeUpRule>(plan.makeUpRule);
  const [combineRule, setCombineRule] = useState<ComponentCombineRule>(plan.combineRule);
  const [reason, setReason] = useState('');
  const [reasonError, setReasonError] = useState<string | null>(null);
  const [migrating, setMigrating] = useState(false);
  const isLegacy = plan.isLegacy === true;
  const readOnly = !plan.canEdit || plan.isLocked;
  const showGroups = !isLegacy || migrating;
  const errors = groupDraftErrors(draft);
  const canSave = showGroups && errors.length === 0 && !isSaving;

  const submit = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (readOnly || !canSave) return;
    const validation = validateReason(reason, PLAN_REASON_REQUIRED_MESSAGE);
    setReasonError(validation);
    if (validation !== null) return;
    onSave({ groups: toGroupsInput(draft), makeUpRule, combineRule, reason: reason.trim() }, () => setReason(''));
  };

  return (
    <form className="mt-4" onSubmit={submit} noValidate>
      {isLegacy ? <LegacyPlanSummary plan={plan} /> : null}
      {isLegacy && !migrating && !readOnly ? (
        <Button type="button" variant="secondary" className="mt-3" onClick={() => setMigrating(true)}>Gruplu plana geç</Button>
      ) : null}
      {showGroups ? <GroupedPlanForm draft={draft} readOnly={readOnly} onChange={setDraft} /> : null}
      {showGroups && errors.length > 0 ? (
        <ul className="mt-3 grid gap-1 text-sm text-red-600">{errors.map(item => <li key={item}>{item}</li>)}</ul>
      ) : null}
      <div className="mt-4 grid gap-4 sm:grid-cols-2">
        <Select label="Bütünleme kuralı" value={makeUpRule} disabled={readOnly} onChange={event => setMakeUpRule(event.target.value as PlanMakeUpRule)}>
          {Object.entries(PLAN_MAKE_UP_RULE_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </Select>
        <Select label="Aynı bileşendeki sınavlar" value={combineRule} disabled={readOnly} onChange={event => setCombineRule(event.target.value as ComponentCombineRule)}>
          {Object.entries(COMBINE_RULE_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
        </Select>
      </div>
      <p className="mt-2 text-sm text-slate-500">Kayıtlı planda etkin kural: {MAKE_UP_POLICY_LABELS[plan.effectiveMakeUpPolicy]}.</p>
      {!readOnly && showGroups ? (
        <>
          <ReasonField value={reason} onChange={value => { setReason(value); setReasonError(null); }} error={reasonError} />
          <Button type="submit" className="mt-3" disabled={!canSave}>{isSaving ? 'Kaydediliyor...' : 'Planı Kaydet'}</Button>
        </>
      ) : null}
    </form>
  );
}
