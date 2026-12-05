// Notlandırma Yönetmeliği sekmesi: harf eşikleri, ağırlıklar, bütünleme politikası, yürürlük dönemi ve sürüm geçmişi.
import { useState } from 'react';
import { Check } from 'lucide-react';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { LoadingState } from '../../components/ui/State';
import { ReasonField, validateReason } from '../../components/ui/ReasonField';
import { Select } from '../../components/ui/Select';
import { useGradingPolicy, useUpdateGradingPolicy } from '../../hooks/useAdmin';
import { useOrganization } from '../../hooks/useOrganization';
import { authStore } from '../../services/authStore';
import type { GradingPolicy, MakeUpPolicy, TermNode } from '../../types/api';
import { ErrorText } from './ErrorText';
import { MAKE_UP_POLICY_LABELS, MAKE_UP_POLICY_NOTES, OUTCOME_THRESHOLD_LABEL, OUTCOME_THRESHOLD_MESSAGE, outcomeThresholdIsValid, parseNumber, POLICY_REASON_REQUIRED_MESSAGE, selectableTerms, termLabel, THRESHOLD_KEYS, THRESHOLD_LABELS, THRESHOLD_ORDER_MESSAGE, thresholdsAreValid, weightsTotal } from './gradingPolicy';
import type { ThresholdKey } from './gradingPolicy';
import { PolicyVersionHistory } from './PolicyVersionHistory';

const SCALE = ['AA', 'BA', 'BB', 'CB', 'CC', 'DC', 'FF'];

export function GradingPanel() {
  const managedIds = authStore.getUser()?.managedFacultyIds ?? [];
  const [pickedFacultyId, setPickedFacultyId] = useState('');
  const facultyId = pickedFacultyId || managedIds[0];
  const organization = useOrganization();
  const policy = useGradingPolicy(facultyId);
  const faculties = organization.data?.faculties ?? [];
  const faculty = facultyId ? faculties.find(item => item.id === facultyId) : faculties[0];

  return (
    <div className="grid gap-5">
      <div>
        <h2 className="text-xl font-semibold text-ink">Notlandırma Yönetmeliği</h2>
        <p className="mt-1 text-sm text-slate-500">Vize, final ve bütünleme sınavlarının final notunu nasıl etkilediğini yapılandırın.</p>
      </div>
      {managedIds.length > 1 ? (
        <Card className="p-5">
          <Select label="Fakülte" value={facultyId} onChange={event => setPickedFacultyId(event.target.value)}>
            {managedIds.map(id => <option key={id} value={id}>{faculties.find(item => item.id === id)?.name ?? 'Fakülte'}</option>)}
          </Select>
        </Card>
      ) : null}
      {policy.isLoading ? <LoadingState label="Notlandırma yönetmeliği yükleniyor..." /> : null}
      {!policy.isLoading && (policy.isError || !policy.data) ? (
        <Card>
          <ErrorText error={policy.error ?? new Error('Notlandırma yönetmeliği alınamadı.')} />
          <div className="px-5 pb-5"><Button variant="secondary" onClick={() => policy.refetch()}>Tekrar Dene</Button></div>
        </Card>
      ) : null}
      {policy.data ? (
        <GradingForm
          key={facultyId ?? 'default'}
          policy={policy.data}
          facultyId={facultyId}
          terms={selectableTerms(faculty)}
          termsLoading={organization.isLoading}
          termsError={organization.isError}
          onRetryTerms={() => organization.refetch()}
        />
      ) : null}
      <PolicyVersionHistory facultyId={facultyId} />
    </div>
  );
}

interface GradingFormProps {
  policy: GradingPolicy;
  facultyId: string | undefined;
  terms: TermNode[];
  termsLoading: boolean;
  termsError: boolean;
  onRetryTerms: () => void;
}

function GradingForm({ policy, facultyId, terms, termsLoading, termsError, onRetryTerms }: GradingFormProps) {
  const save = useUpdateGradingPolicy();
  const [thresholds, setThresholds] = useState<Record<ThresholdKey, string>>({
    aaMinimum: String(policy.aaMinimum),
    baMinimum: String(policy.baMinimum),
    bbMinimum: String(policy.bbMinimum),
    cbMinimum: String(policy.cbMinimum),
    ccMinimum: String(policy.ccMinimum),
    dcMinimum: String(policy.dcMinimum),
  });
  const [midterm, setMidterm] = useState(String(policy.midtermWeight));
  const [final, setFinal] = useState(String(policy.finalWeight));
  const [makeUpPolicy, setMakeUpPolicy] = useState<MakeUpPolicy>(policy.makeUpPolicy);
  const [effectiveTermId, setEffectiveTermId] = useState('');
  const [outcomeThreshold, setOutcomeThreshold] = useState(String(policy.outcomeSuccessThreshold ?? ''));
  const [reason, setReason] = useState('');
  const [reasonError, setReasonError] = useState<string | null>(null);
  const thresholdsOk = thresholdsAreValid(thresholds);
  const total = weightsTotal(midterm, final);
  const totalOk = total === 100;
  const outcomeThresholdOk = outcomeThresholdIsValid(outcomeThreshold);
  const canSave = thresholdsOk && totalOk && outcomeThresholdOk && !save.isPending;

  function submit() {
    const validation = validateReason(reason, POLICY_REASON_REQUIRED_MESSAGE);
    setReasonError(validation);
    if (validation !== null) return;
    const finalWeight = parseNumber(final) ?? 0;
    save.mutate({
      aaMinimum: parseNumber(thresholds.aaMinimum) ?? 0,
      baMinimum: parseNumber(thresholds.baMinimum) ?? 0,
      bbMinimum: parseNumber(thresholds.bbMinimum) ?? 0,
      cbMinimum: parseNumber(thresholds.cbMinimum) ?? 0,
      ccMinimum: parseNumber(thresholds.ccMinimum) ?? 0,
      dcMinimum: parseNumber(thresholds.dcMinimum) ?? 0,
      midtermWeight: parseNumber(midterm) ?? 0,
      finalWeight,
      makeUpWeight: finalWeight,
      makeUpPolicy,
      facultyId,
      effectiveTermId: effectiveTermId || undefined,
      reason: reason.trim(),
      outcomeSuccessThreshold: parseNumber(outcomeThreshold) ?? undefined,
    }, { onSuccess: () => setReason('') });
  }

  return (
    <div className="grid gap-5">
      <p className="text-sm text-slate-500">
        {policy.versionNo > 0
          ? `Gösterilen değerler: Sürüm ${policy.versionNo}, yürürlük ${policy.effectiveTermName}.`
          : 'Henüz sürüm kaydedilmedi; varsayılan değerler gösteriliyor.'}
      </p>
      <div className="grid gap-5 lg:grid-cols-2">
        <Card className="p-6">
          <h3 className="text-lg font-semibold text-ink">Notlandırma Şeması</h3>
          <p className="mt-4 text-sm font-semibold text-slate-500">Seçili Şema</p>
          <p className="mt-2 rounded-lg border border-slate-200 bg-slate-50 px-4 py-3 text-sm text-slate-700">AA – BA – BB – CB – CC – DC – FF</p>
          <p className="mt-4 text-sm font-semibold text-slate-500">Not Ölçeği</p>
          <div className="mt-2 flex flex-wrap gap-2">
            {SCALE.map(letter => <span key={letter} className="rounded-full border border-slate-200 bg-slate-50 px-3 py-1 text-xs font-semibold text-slate-700">{letter}</span>)}
          </div>
          <p className="mt-5 text-sm font-semibold text-slate-500">Harf alt sınırları</p>
          <div className="mt-2 grid grid-cols-2 gap-3 sm:grid-cols-3">
            {THRESHOLD_KEYS.map(key => (
              <Input
                key={key}
                label={`${THRESHOLD_LABELS[key]} alt sınırı`}
                type="number"
                inputMode="decimal"
                value={thresholds[key]}
                onChange={event => setThresholds({ ...thresholds, [key]: event.target.value })}
              />
            ))}
          </div>
          <p className="mt-2 text-xs text-slate-500">DC alt sınırının altı FF sayılır.</p>
          {!thresholdsOk ? <p className="mt-3 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">{THRESHOLD_ORDER_MESSAGE}</p> : null}
        </Card>
        <Card className="p-6">
          <h3 className="text-lg font-semibold text-ink">Sınav Ağırlıkları</h3>
          <div className="mt-5 grid gap-4">
            <WeightRow label="Vize Ağırlığı" value={midterm} onChange={setMidterm} />
            <WeightRow label="Final Ağırlığı" value={final} onChange={setFinal} />
            <WeightRow label="Bütünleme Ağırlığı" value={final} disabled />
          </div>
          <div className="mt-5 border-t border-slate-200 pt-4">
            <p className={`flex items-center gap-1 text-sm font-semibold ${totalOk ? 'text-green-600' : 'text-red-600'}`} aria-live="polite">
              Vize + Final Toplamı: {total}%{totalOk ? <Check size={16} aria-label="Geçerli" /> : null}
            </p>
            {!totalOk ? <p className="mt-1 text-sm text-red-600">Vize ve final ağırlıkları toplamı 100 olmalıdır.</p> : null}
            <p className="mt-2 text-sm text-slate-500">{MAKE_UP_POLICY_NOTES[makeUpPolicy]}</p>
          </div>
        </Card>
      </div>
      <Card className="p-6">
        <h3 className="text-lg font-semibold text-ink">Yeni sürüm</h3>
        <p className="mt-1 text-sm text-slate-500">Kaydetmek mevcut kuralı değiştirmez, yeni bir sürüm oluşturur. Kapalı ve arşivlenmiş dönemler etkilenmez.</p>
        <div className="mt-4 grid gap-4 sm:grid-cols-2">
          <Select label="Yürürlük dönemi" value={effectiveTermId} onChange={event => setEffectiveTermId(event.target.value)} disabled={termsLoading}>
            <option value="">{termsLoading ? 'Dönemler yükleniyor...' : 'En erken açık dönem (varsayılan)'}</option>
            {terms.map(term => <option key={term.id} value={term.id}>{termLabel(term)}</option>)}
          </Select>
          <Select label="Bütünleme politikası" value={makeUpPolicy} onChange={event => setMakeUpPolicy(event.target.value as MakeUpPolicy)}>
            {Object.entries(MAKE_UP_POLICY_LABELS).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </Select>
        </div>
        <div className="mt-4 grid gap-2 sm:max-w-xs">
          <Input
            label={OUTCOME_THRESHOLD_LABEL}
            type="number"
            inputMode="decimal"
            min={0}
            max={100}
            value={outcomeThreshold}
            onChange={event => setOutcomeThreshold(event.target.value)}
          />
          <p className="text-xs text-slate-500">Başarı oranı bu eşiğin altında kalan öğrenme çıktısı "Düşük" sayılır.</p>
          {!outcomeThresholdOk ? <p className="text-sm text-red-600" role="alert">{OUTCOME_THRESHOLD_MESSAGE}</p> : null}
        </div>
        {termsError ? (
          <div className="mt-3 flex flex-wrap items-center gap-3 text-sm text-red-700">
            <span>Dönem listesi alınamadı.</span>
            <Button variant="secondary" onClick={onRetryTerms}>Dönemleri Tekrar Dene</Button>
          </div>
        ) : null}
        {!termsLoading && !termsError && terms.length === 0 ? <p className="mt-3 text-sm text-amber-800">Seçilebilecek açık dönem bulunmuyor.</p> : null}
        <ReasonField value={reason} onChange={value => { setReason(value); setReasonError(null); }} error={reasonError} />
      </Card>
      <div className="flex flex-wrap items-center gap-3">
        <Button onClick={submit} disabled={!canSave}>{save.isPending ? 'Kaydediliyor...' : 'Kaydet'}</Button>
        {save.isSuccess ? <span className="text-sm text-green-600">Notlandırma yönetmeliği kaydedildi.</span> : null}
      </div>
      {save.isError ? <ErrorText error={save.error} /> : null}
    </div>
  );
}

function WeightRow({ label, value, onChange, disabled = false }: { label: string; value: string; onChange?: (value: string) => void; disabled?: boolean }) {
  return (
    <label className="flex items-center justify-between gap-4 text-sm font-semibold text-slate-700">
      {label}
      <span className="flex items-center gap-2">
        <input
          type="number"
          inputMode="decimal"
          aria-label={label}
          className="h-11 w-24 rounded-lg border border-slate-300 bg-white px-3 text-center outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100 disabled:bg-slate-50 disabled:text-slate-400"
          value={value}
          disabled={disabled}
          onChange={event => onChange?.(event.target.value)}
        />
        %
      </span>
    </label>
  );
}
