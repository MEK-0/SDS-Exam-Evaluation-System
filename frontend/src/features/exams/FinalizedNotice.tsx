/* Kesinleşmiş sınavda rozet, açıklama ve düzeltme uyarısı metinlerini sunar. */
import { Badge } from '../../components/ui/Badge';

export const FINALIZED_CORRECTION_WARNING = 'Bu sınav kesinleşti. Düzeltme sabitlenmiş sonucu değiştirir; eski ve yeni değer gerekçesiyle denetim kaydına yazılır.';

export function FinalizedNotice({ finalizedAt, description }: { finalizedAt: string | null; description: string }) {
  return (
    <div role="status" className="mt-4 flex flex-wrap items-center gap-3 rounded-lg border border-emerald-200 bg-emerald-50 p-3 text-sm text-emerald-800">
      <Badge tone="success">Kesinleşti</Badge>
      {finalizedAt ? <span>{new Date(finalizedAt).toLocaleDateString('tr-TR')}</span> : null}
      <span>{description}</span>
    </div>
  );
}

export function FinalizedCorrectionWarning() {
  return <p className="mt-4 rounded-lg border border-amber-300 bg-amber-50 p-3 text-sm font-semibold text-amber-900">{FINALIZED_CORRECTION_WARNING}</p>;
}
