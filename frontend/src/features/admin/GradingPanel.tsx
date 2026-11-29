// Notlandırma Yönetmeliği sekmesi: harf eşikleri, ölçek rozetleri ve vize/final ağırlıkları.
import { useState } from 'react';
import { Check } from 'lucide-react';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { Input } from '../../components/ui/Input';
import { LoadingState } from '../../components/ui/State';
import { useGradingPolicy, useUpdateGradingPolicy } from '../../hooks/useAdmin';
import type { GradingPolicy } from '../../types/api';
import { ErrorText } from './ErrorText';
import { parseNumber, THRESHOLD_KEYS, THRESHOLD_LABELS, THRESHOLD_ORDER_MESSAGE, thresholdsAreValid, weightsTotal } from './gradingPolicy';
import type { ThresholdKey } from './gradingPolicy';

const SCALE = ['AA', 'BA', 'BB', 'CB', 'CC', 'DC', 'FF'];

export function GradingPanel() {
  const policy = useGradingPolicy();
  if (policy.isLoading) return <LoadingState label="Notlandırma yönetmeliği yükleniyor..." />;
  if (policy.isError || !policy.data) {
    return (
      <Card>
        <ErrorText error={policy.error ?? new Error('Notlandırma yönetmeliği alınamadı.')} />
        <div className="px-5 pb-5"><Button variant="secondary" onClick={() => policy.refetch()}>Tekrar Dene</Button></div>
      </Card>
    );
  }
  return <GradingForm policy={policy.data} />;
}

function GradingForm({ policy }: { policy: GradingPolicy }) {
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
  const thresholdsOk = thresholdsAreValid(thresholds);
  const total = weightsTotal(midterm, final);
  const totalOk = total === 100;
  const canSave = thresholdsOk && totalOk && !save.isPending;

  function submit() {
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
    });
  }

  return (
    <div className="grid gap-5">
      <div>
        <h2 className="text-xl font-semibold text-ink">Notlandırma Yönetmeliği</h2>
        <p className="mt-1 text-sm text-slate-500">Vize, final ve bütünleme sınavlarının final notunu nasıl etkilediğini yapılandırın.</p>
      </div>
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
            <p className="mt-2 text-sm text-slate-500">Not: Bütünleme, final sınavının yerini alır ve aynı ağırlığa sahiptir.</p>
          </div>
        </Card>
      </div>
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
