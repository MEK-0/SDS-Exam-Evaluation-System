// Sınav analizinin özet kartlarını sunucunun hesapladığı değerlerle gösterir.
import { Card } from '../../components/ui/Card';
import type { AnalysisSummary } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function SummaryCards({ summary }: { summary: AnalysisSummary }) {
  const cards = [
    { label: 'Toplam Öğrenci', value: formatNumber(summary.totalStudents), tone: 'bg-blue-100' },
    { label: 'Katılan Öğrenci', value: formatNumber(summary.participatingStudents), tone: 'bg-blue-100' },
    { label: 'Sınava Girmeyen', value: formatNumber(summary.absentStudents), tone: 'bg-slate-100' },
    { label: 'Ortalama Puan', value: formatNumber(summary.average), tone: 'bg-amber-100' },
    { label: '0–15 Puan Hariç Ortalama', value: formatNumber(summary.averageExcludingLowScores), tone: 'bg-amber-100' },
    { label: 'Geçme Oranı', value: formatPercent(summary.successRate, summary.successMessage ?? '—'), tone: 'bg-emerald-100' },
    { label: 'Geçen Öğrenci', value: formatNumber(summary.passedCount), tone: 'bg-emerald-100' },
    { label: 'Medyan', value: formatNumber(summary.median), tone: 'bg-violet-100' },
    { label: 'Standart Sapma', value: formatNumber(summary.standardDeviation), tone: 'bg-rose-100' },
    { label: 'Min / Maks', value: `${formatNumber(summary.minimum)} / ${formatNumber(summary.maximum)}`, tone: 'bg-cyan-100' },
  ];

  return (
    <div className="grid gap-2">
      <div className="grid grid-cols-2 gap-3 sm:grid-cols-3 lg:grid-cols-5">
        {cards.map(card => (
          <Card key={card.label} className="analysis-stat p-4">
            <div className={`mb-3 h-9 w-9 rounded-lg ${card.tone}`} />
            <p className="text-2xl font-bold text-ink">{card.value}</p>
            <p className="mt-1 text-xs font-medium text-slate-500">{card.label}</p>
          </Card>
        ))}
      </div>
      {summary.successThreshold !== null && (
        <p className="text-xs text-slate-500">Geçme sınırı: {formatNumber(summary.successThreshold)} puan. Sınava girmeyenler ölçülere katılmaz.</p>
      )}
    </div>
  );
}
