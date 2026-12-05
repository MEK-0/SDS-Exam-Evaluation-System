// Öğrenme çıktısının başarı durumunu ve soru bazlı hesap açıklamasını gösterir.
import { Badge } from '../../components/ui/Badge';
import type { OutcomeContribution } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function OutcomeStatusBadge({ status }: { status: string }) {
  const tone = status === 'Başarılı' ? 'success' : status === 'Düşük' ? 'warning' : 'neutral';
  return <Badge tone={tone}>{status}</Badge>;
}

export function ContributionDetails({ contributions }: { contributions: OutcomeContribution[] }) {
  if (contributions.length === 0) return null;
  return (
    <details className="mt-2 text-xs">
      <summary className="cursor-pointer font-semibold text-brand-700">Hesap açıklaması</summary>
      <p className="mt-2 text-slate-500">Her sorunun katkısı, soru puanı ve çıktıya ayrılan pay ile ağırlıklandırılır; katkıların toplamı başarı oranını verir.</p>
      <div className="mt-2 overflow-x-auto">
        <table className="w-full min-w-[420px] text-left">
          <thead>
            <tr className="border-b text-slate-500">
              {['Soru', 'Puan', 'Pay', 'Soru başarısı', 'Katkı'].map(label => <th key={label} className="p-2">{label}</th>)}
            </tr>
          </thead>
          <tbody>
            {contributions.map(item => (
              <tr key={item.questionNumber} className="border-b border-slate-100">
                <td className="p-2">S{item.questionNumber}{item.isExcluded ? ' (iptal)' : ''}</td>
                <td className="p-2">{formatNumber(item.points)}</td>
                <td className="p-2">{formatPercent(item.sharePercent)}</td>
                <td className="p-2">{formatPercent(item.successRate)}</td>
                <td className="p-2">{formatNumber(item.contribution)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </details>
  );
}
