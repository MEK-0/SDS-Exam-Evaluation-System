// Not değişikliği gerekçesi için zorunlu metin alanını, doğrulamasını ve kişisel veri uyarısını sunar.
import { useId } from 'react';

export const REASON_REQUIRED_MESSAGE = 'Not değişikliği için gerekçe girilmelidir.';
export const REASON_PRIVACY_HINT = 'Gerekçeye öğrenci adı veya numarası yazmayın; denetim kaydında yalnız gerekçe metni saklanır.';

export function validateReason(value: string, message = REASON_REQUIRED_MESSAGE): string | null {
  return value.trim().length === 0 ? message : null;
}

interface ReasonFieldProps {
  value: string;
  onChange: (value: string) => void;
  error?: string | null;
  label?: string;
}

export function ReasonField({ value, onChange, error = null, label = 'Gerekçe' }: ReasonFieldProps) {
  const id = useId();
  const hintId = `${id}-hint`;
  const errorId = `${id}-error`;
  return (
    <div className="mt-4 grid gap-1.5">
      <label htmlFor={id} className="text-sm font-medium text-slate-700">{label}</label>
      <textarea
        id={id}
        value={value}
        maxLength={1000}
        rows={3}
        required
        aria-required="true"
        aria-invalid={error ? 'true' : 'false'}
        aria-describedby={error ? `${hintId} ${errorId}` : hintId}
        onChange={event => onChange(event.target.value)}
        className="rounded-md border border-slate-300 bg-white px-3 py-2 text-sm outline-none focus:border-brand-500 focus:ring-2 focus:ring-brand-100"
      />
      <p id={hintId} className="text-xs text-slate-500">{REASON_PRIVACY_HINT}</p>
      {error ? <p id={errorId} role="alert" className="text-xs text-red-700">{error}</p> : null}
    </div>
  );
}
