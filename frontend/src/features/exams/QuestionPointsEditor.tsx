// Elle puanlanan soruların azami puan alanlarını, eşit dağıtımı ve toplam göstergesini sunar.
import type { ReactNode } from 'react';
import { Button } from '../../components/ui/Button';

interface QuestionPointsEditorProps {
  title: string;
  points: string[];
  total: number;
  target: number | null;
  disabled?: boolean;
  firstQuestionNumber?: number;
  actions?: ReactNode;
  onChange: (index: number, value: string) => void;
  onDistribute?: () => void;
}

export function QuestionPointsEditor({ title, points, total, target, disabled = false, firstQuestionNumber = 1, actions, onChange, onDistribute }: QuestionPointsEditorProps) {
  const matches = target !== null && Math.abs(total - target) <= 0.0001;
  return (
    <section className="mt-6">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <h2 className="text-lg font-semibold text-ink">{title}</h2>
        <div className="flex flex-wrap gap-3">
          {onDistribute && <Button variant="secondary" onClick={onDistribute} disabled={disabled}>Eşit dağıt</Button>}
          {actions}
        </div>
      </div>
      <div className="mt-3 grid grid-cols-2 gap-3 sm:grid-cols-4 lg:grid-cols-6">
        {points.map((value, index) => (
          <label key={index} className="grid gap-1 text-xs font-medium text-slate-600">
            Soru {firstQuestionNumber + index} azami puanı
            <input type="text" inputMode="decimal" disabled={disabled} value={value} onChange={event => onChange(index, event.target.value)} className="min-h-10 w-full rounded-lg border border-slate-200 px-3 text-sm disabled:bg-slate-50" />
          </label>
        ))}
      </div>
      <p data-testid="points-total" className={`mt-3 text-sm font-semibold ${target === null || matches ? 'text-slate-600' : 'text-red-700'}`}>
        Toplam: {total}{target === null ? '' : ` / ${target}`}
      </p>
    </section>
  );
}
