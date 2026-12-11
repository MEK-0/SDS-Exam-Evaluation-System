// Öğrenme çıktılarının ölçen soru, puan, öğrenci sayısı, başarı ve durum bilgilerini listeler.
import { Card } from '../../components/ui/Card';
import { EmptyState } from '../../components/ui/State';
import type { LearningOutcomeAnalysis } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';
import { ContributionDetails, OutcomeStatusBadge } from './OutcomeDetails';

const COLUMNS = ['#', 'Öğrenme Çıktısı', 'Eşleşen Sorular', 'Soru Sayısı', 'Dağıtılan Puan', 'Öğrenci Sayısı', 'Başarı Oranı', 'Durum'];

export function OutcomeTable({ outcomes, threshold }: { outcomes: LearningOutcomeAnalysis[]; threshold: number | null | undefined }) {
  return (
    <Card tourId="outcome-success" className="p-5">
      <h2 className="text-base font-bold text-ink">Öğrenme Çıktıları ve Soru Eşleşmeleri</h2>
      {threshold !== null && threshold !== undefined && <p className="mt-1 text-sm text-slate-500">Başarı eşiği: {formatPercent(threshold)}</p>}
      {outcomes.length === 0 ? <EmptyState title="Öğrenme çıktısı yok" description="Bu sınavın dersinde tanımlı öğrenme çıktısı bulunmuyor." /> : (
        <div className="mt-5 overflow-x-auto">
          <table aria-label="Öğrenme çıktıları" className="w-full min-w-[920px] text-left text-sm">
            <thead>
              <tr className="border-b border-slate-200 text-slate-500">
                {COLUMNS.map(column => <th key={column} className="p-3">{column}</th>)}
              </tr>
            </thead>
            <tbody>
              {outcomes.map((item, index) => {
                const rate = item.roundedSuccessRate ?? item.successRate;
                return (
                  <tr className="border-b border-slate-100 align-top" key={item.id}>
                    <td className="p-3">{index + 1}</td>
                    <td className="max-w-[420px] p-3">
                      {item.code && <span className="mr-2 font-semibold">{item.code}</span>}
                      <span>{item.description}</span>
                      <ContributionDetails contributions={item.contributions ?? []} />
                    </td>
                    <td className="p-3">
                      <div className="flex flex-wrap gap-1">
                        {item.shares.map(share => (
                          <span className="rounded bg-amber-100 px-2 py-1 text-xs" key={share.questionNumber}>
                            {share.sharePercent === 100 ? `S${share.questionNumber}` : `S${share.questionNumber} · ${formatPercent(share.sharePercent)}`}
                          </span>
                        ))}
                        {item.shares.length === 0 && '—'}
                      </div>
                    </td>
                    <td className="p-3">{formatNumber(item.measuringQuestionCount)}</td>
                    <td className="p-3">{formatNumber(item.distributedPoints)}</td>
                    <td className="p-3">{formatNumber(item.studentCount)}</td>
                    <td className="p-3">
                      <div className="flex items-center gap-3">
                        <div className="h-2 w-24 rounded-full bg-slate-100"><div className="h-2 rounded-full bg-brand-500" style={{ width: `${rate ?? 0}%` }} /></div>
                        {formatPercent(rate)}
                      </div>
                    </td>
                    <td className="p-3">{item.status ? <OutcomeStatusBadge status={item.status} /> : '—'}</td>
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
