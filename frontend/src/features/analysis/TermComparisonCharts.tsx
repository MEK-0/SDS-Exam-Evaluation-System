// Dönemlerin ortalama, geçme oranı ve öğrenme çıktısı başarılarını grafikle gösterir.
import { Bar, BarChart, CartesianGrid, Legend, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { Card } from '../../components/ui/Card';
import type { ComparisonOutcome, TermComparisonRow } from '../../types/api';
import { formatNumber } from './formatNumber';

const OUTCOME_COLORS = ['#e5b52f', '#3b82f6', '#10b981', '#8b5cf6', '#f97316', '#0ea5e9', '#ef4444', '#64748b'];

const tooltipValue = (value: number) => formatNumber(value);

export function TermComparisonCharts({ terms, outcomes }: { terms: TermComparisonRow[]; outcomes: ComparisonOutcome[] }) {
  const summary = terms.map(term => ({ name: term.termName, average: term.average, passRate: term.passRate }));
  const achievements = terms.map(term => ({
    name: term.termName,
    ...Object.fromEntries(term.outcomes.map(item => [item.outcomeId, item.successRate])),
  }));

  return (
    <div className="grid gap-6 lg:grid-cols-2">
      <Card className="min-w-0 p-5">
        <h2 className="text-base font-bold text-ink">Ortalama ve Geçme Oranı</h2>
        <div className="mt-5 h-72">
          <ResponsiveContainer width="100%" height="100%">
            <BarChart data={summary}>
              <CartesianGrid strokeDasharray="3 3" vertical={false} />
              <XAxis dataKey="name" fontSize={11} />
              <YAxis domain={[0, 100]} fontSize={11} />
              <Tooltip formatter={tooltipValue} />
              <Legend />
              <Bar dataKey="average" name="Ortalama" fill="#e5b52f" radius={[4, 4, 0, 0]} />
              <Bar dataKey="passRate" name="Geçme oranı (%)" fill="#3b82f6" radius={[4, 4, 0, 0]} />
            </BarChart>
          </ResponsiveContainer>
        </div>
      </Card>
      {outcomes.length > 0 && (
        <Card className="min-w-0 p-5">
          <h2 className="text-base font-bold text-ink">Öğrenme Çıktısı Grafiği (%)</h2>
          <div className="mt-5 h-72">
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={achievements}>
                <CartesianGrid strokeDasharray="3 3" vertical={false} />
                <XAxis dataKey="name" fontSize={11} />
                <YAxis domain={[0, 100]} fontSize={11} />
                <Tooltip formatter={tooltipValue} />
                <Legend />
                {outcomes.map((outcome, index) => (
                  <Bar
                    key={outcome.outcomeId}
                    dataKey={outcome.outcomeId}
                    name={`${outcome.code} (sürüm ${outcome.versionNo})`}
                    fill={OUTCOME_COLORS[index % OUTCOME_COLORS.length]}
                  />
                ))}
              </BarChart>
            </ResponsiveContainer>
          </div>
        </Card>
      )}
    </div>
  );
}
