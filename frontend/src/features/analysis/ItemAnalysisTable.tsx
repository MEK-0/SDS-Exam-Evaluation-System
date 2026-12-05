// Soru bazında doğru, yanlış, boş, güçlük ve ayırt edicilik değerlerini tablo olarak gösterir.
import { Card } from '../../components/ui/Card';
import { EmptyState } from '../../components/ui/State';
import type { QuestionAnalysis } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

const INSUFFICIENT_DATA = 'Yetersiz veri';
const COLUMNS = ['Soru', 'Puan', 'Ortalama puan', 'Doğru', 'Yanlış', 'Boş', 'Güçlük (p)', 'Zorluk (1–5)', 'Ayırt edicilik (D)'];

function countText(count: number | null | undefined, rate: number | null | undefined): string {
  if (count === null || count === undefined) return '—';
  return `${formatNumber(count)} (${formatPercent(rate)})`;
}

export function ItemAnalysisTable({ questions }: { questions: QuestionAnalysis[] }) {
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Madde Güçlüğü ve Ayırt Edicilik</h2>
      <p className="mt-1 text-sm text-slate-500">Ayırt edicilik, üst ve alt %27 gruplarının farkıdır; yeterli katılım yoksa hesaplanmaz.</p>
      {questions.length === 0 ? <EmptyState title="Soru analizi yok" description="Bu sınav için soru bazında veri bulunmuyor." /> : (
        <div className="mt-4 overflow-x-auto">
          <table aria-label="Madde analizi" className="w-full min-w-[860px] text-left text-sm">
            <thead>
              <tr className="border-b border-slate-200 text-slate-500">
                {COLUMNS.map(column => <th key={column} className="p-3">{column}</th>)}
              </tr>
            </thead>
            <tbody>
              {questions.map(item => {
                const hasChoiceCounts = item.wrongCount !== null && item.wrongCount !== undefined;
                return (
                  <tr key={item.questionNumber} className="border-b border-slate-100">
                    <td className="p-3 font-semibold">S{item.questionNumber}</td>
                    <td className="p-3">{formatNumber(item.points)}</td>
                    <td className="p-3">{formatNumber(item.meanPoints)}</td>
                    <td className="p-3">{hasChoiceCounts ? countText(item.correctCount, item.correctRate) : '—'}</td>
                    <td className="p-3">{countText(item.wrongCount, item.wrongRate)}</td>
                    <td className="p-3">{countText(item.blankCount, item.blankRate)}</td>
                    <td className="p-3">{formatNumber(item.difficulty, INSUFFICIENT_DATA)}</td>
                    <td className="p-3">{formatNumber(item.difficultyLevel)}</td>
                    <td className="p-3">{formatNumber(item.discrimination, item.discriminationNote ?? INSUFFICIENT_DATA)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
    </Card>
  );
}
