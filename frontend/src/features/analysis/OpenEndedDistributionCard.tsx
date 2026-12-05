// Açık uçlu soruların puan dilimlerine göre öğrenci dağılımını gösterir.
import { Card } from '../../components/ui/Card';
import type { OpenEndedDistribution } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function OpenEndedDistributionCard({ items }: { items: OpenEndedDistribution[] }) {
  if (items.length === 0) return null;
  const labels = items[0].bands.map(band => band.label);
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Açık Uçlu Soru Puan Dağılımı</h2>
      <p className="mt-1 text-sm text-slate-500">Alınan puanın azami puana oranına göre öğrenci sayıları</p>
      <div className="mt-4 overflow-x-auto">
        <table aria-label="Açık uçlu puan dağılımı" className="w-full min-w-[760px] text-left text-sm">
          <thead>
            <tr className="border-b border-slate-200 text-slate-500">
              {['Soru', 'Azami puan', 'Katılan', 'Ortalama', ...labels].map(label => <th key={label} className="p-3">{label}</th>)}
            </tr>
          </thead>
          <tbody>
            {items.map(item => (
              <tr key={item.questionNumber} className="border-b border-slate-100">
                <td className="p-3 font-semibold">S{item.questionNumber}</td>
                <td className="p-3">{formatNumber(item.maximumPoints)}</td>
                <td className="p-3">{formatNumber(item.participatingCount)}</td>
                <td className="p-3">{formatNumber(item.averageScore)}</td>
                {item.bands.map(band => <td key={band.label} className="p-3">{formatNumber(band.count)} ({formatPercent(band.percentage)})</td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}
