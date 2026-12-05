// Her sorunun başarı oranını halka göstergeyle sunar.
import { Card } from '../../components/ui/Card';
import type { QuestionAnalysis } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function QuestionSuccessCard({ questions }: { questions: QuestionAnalysis[] }) {
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Soru Bazlı Başarı Analizi</h2>
      <p className="mt-1 text-sm text-slate-500">Her sorunun genel doğruluk oranları</p>
      <div className="mt-6 flex gap-5 overflow-x-auto pb-3">
        {questions.map(item => (
          <div key={item.questionNumber} className="min-w-[88px] text-center">
            <div className="mx-auto grid h-16 w-16 place-items-center rounded-full" style={{ background: `conic-gradient(#ffd200 ${item.successRate}%, #edf0f2 0)` }}>
              <div className="grid h-12 w-12 place-items-center rounded-full bg-white text-[11px] font-bold text-ink">{formatPercent(item.successRate)}</div>
            </div>
            <p className="mt-2 text-xs font-semibold text-slate-600">S{item.questionNumber}</p>
            {item.maximumPoints !== undefined && item.maximumPoints !== null && (
              <p className="text-xs text-slate-500">Ort. {formatNumber(item.averageScore)} / {formatNumber(item.maximumPoints)}</p>
            )}
          </div>
        ))}
      </div>
    </Card>
  );
}
