/* İptal önerilerini onay/ret düğmeleriyle listeler ve bekleyen öneri uyarısını sunar. */
import { Check, X } from 'lucide-react';
import { Button } from '../../components/ui/Button';
import type { CancellationSuggestion, QuestionCancellationPolicy } from '../../types/api';

const policyText: Record<QuestionCancellationPolicy, string> = {
  AwardFullPoints: 'Herkese tam puan',
  DeductAndScale: 'Toplamdan düş ve 100’e oranla',
};

interface PanelProps {
  suggestions: CancellationSuggestion[];
  busy: boolean;
  onDecide: (suggestionId: string, decision: 'approve' | 'reject') => void;
}

export function CancellationSuggestionsPanel({ suggestions, busy, onDecide }: PanelProps) {
  const pending = suggestions.filter(item => item.status === 'Pending');
  if (suggestions.length === 0) return null;
  return (
    <section aria-label="İptal önerileri" className="mt-6 rounded-xl border border-amber-200 bg-amber-50 p-4">
      <h2 className="font-semibold text-ink">İptal Önerileri <span className="text-sm font-normal text-amber-800">({pending.length} bekleyen)</span></h2>
      <p className="mt-1 text-sm text-slate-600">Bir kitapçıkta iptal edilen sorunun diğer kitapçıklardaki karşılığı için öneri sunulur. Onaylanmadan veya reddedilmeden notlar kesinleştirilemez.</p>
      <div className="mt-3 grid gap-3">
        {suggestions.map(item => (
          <div key={item.id} className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-amber-200 bg-white p-3 text-sm">
            <p className="text-ink">
              Kitapçık {item.sourceBookletCode} Soru {item.sourceQuestionNumber} → Kitapçık {item.targetBookletCode} Soru {item.targetQuestionNumber}
              <span className="ml-2 text-slate-500">({policyText[item.policy]})</span>
            </p>
            {item.status === 'Pending' ? (
              <div className="flex gap-2">
                <Button onClick={() => onDecide(item.id, 'approve')} disabled={busy}><Check size={16} />Onayla</Button>
                <Button variant="secondary" onClick={() => onDecide(item.id, 'reject')} disabled={busy}><X size={16} />Reddet</Button>
              </div>
            ) : (
              <span className="text-slate-500">{item.status === 'Approved' ? 'Onaylandı' : 'Reddedildi'}</span>
            )}
          </div>
        ))}
      </div>
    </section>
  );
}

export function PendingSuggestionsNotice({ count }: { count: number }) {
  if (count <= 0) return null;
  return (
    <p className="mt-5 rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
      {count} bekleyen iptal önerisi var. Cevap Anahtarı adımında her öneriyi onaylayın veya reddedin; aksi halde sınav tamamlanamaz.
    </p>
  );
}
