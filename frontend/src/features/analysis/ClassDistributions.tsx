// Harf notu dağılımını ve form puan aralıklarını gösterir.
import { Card } from '../../components/ui/Card';
import type { LetterCount, ScoreRange } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function ClassDistributions({ letters, ranges }: { letters: LetterCount[]; ranges: ScoreRange[] }) {
  if (letters.length === 0 && ranges.length === 0) return null;
  return (
    <div className="grid gap-5 lg:grid-cols-2">
      <Card className="p-5">
        <h2 className="text-base font-bold text-ink">Harf Notu Dağılımı</h2>
        <div className="mt-5 flex flex-wrap gap-3">
          {letters.map(item => (
            <div key={item.letter} className="min-w-20 rounded-lg bg-amber-50 px-4 py-3 text-center">
              <p className="font-semibold text-amber-800">{item.letter}</p>
              <p className="mt-1 text-sm text-slate-700">{formatNumber(item.count)}</p>
              <p className="text-xs text-slate-500">{formatPercent(item.percentage)}</p>
            </div>
          ))}
        </div>
      </Card>
      <Card className="p-5">
        <h2 className="text-base font-bold text-ink">Puan Aralıkları</h2>
        <div className="mt-4 overflow-x-auto">
          <table aria-label="Puan aralıkları" className="w-full text-left text-sm">
            <thead>
              <tr className="border-b border-slate-200 text-slate-500">
                <th className="p-2">Puan aralığı</th>
                <th className="p-2">Öğrenci</th>
                <th className="p-2">Yüzde</th>
              </tr>
            </thead>
            <tbody>
              {ranges.map(item => (
                <tr key={item.label} className="border-b border-slate-100">
                  <td className="p-2">{item.label}</td>
                  <td className="p-2">{formatNumber(item.count)}</td>
                  <td className="p-2">{formatPercent(item.percentage)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </Card>
    </div>
  );
}
