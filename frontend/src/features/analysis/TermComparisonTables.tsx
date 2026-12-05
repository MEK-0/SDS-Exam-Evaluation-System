// Dönem özetini, öğrenme çıktısı başarılarını ve değişen çıktı tanımlarını tablo olarak gösterir.
import { Badge } from '../../components/ui/Badge';
import { Card } from '../../components/ui/Card';
import type { ComparisonOutcome, OutcomeDefinitionChange, TermComparisonRow } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

const NO_DATA = 'Veri yok';
const NOT_MEASURED = 'Ölçülmedi';
const TERM_COLUMNS = ['Dönem', 'Katılan', 'Ortalama', 'Geçme oranı', 'Sabitlenme', 'ÖÇ sürümü'];

export function TermSummaryTable({ terms }: { terms: TermComparisonRow[] }) {
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">Dönemler</h2>
      <div className="mt-4 overflow-x-auto">
        <table aria-label="Dönem özeti" className="w-full min-w-[720px] text-left text-sm">
          <thead>
            <tr className="border-b border-slate-200 text-slate-500">
              {TERM_COLUMNS.map(column => <th key={column} className="p-3">{column}</th>)}
            </tr>
          </thead>
          <tbody>
            {terms.map(term => (
              <tr key={term.courseId} className="border-b border-slate-100 align-top">
                <td className="p-3">
                  <p className="font-semibold text-ink">{term.termName}</p>
                  {term.note && <p className="mt-1 max-w-[320px] text-xs text-slate-500">{term.note}</p>}
                </td>
                <td className="p-3">{term.hasData ? formatNumber(term.participatingStudents) : NO_DATA}</td>
                <td className="p-3">{term.hasData ? formatNumber(term.average) : NO_DATA}</td>
                <td className="p-3">{term.hasData ? formatPercent(term.passRate) : NO_DATA}</td>
                <td className="p-3">
                  <Badge tone={term.isFrozen ? 'success' : 'neutral'}>{term.isFrozen ? 'Sabitlenmiş' : 'Sabitlenmemiş'}</Badge>
                </td>
                <td className="p-3">
                  <span className="mr-2">{term.outcomeVersionNos.length > 0 ? term.outcomeVersionNos.join(', ') : '—'}</span>
                  {term.outcomeVersionChanged && <Badge tone="warning">Sürüm değişti</Badge>}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}

function outcomeText(term: TermComparisonRow, outcomeId: string): string {
  if (!term.hasData) return NO_DATA;
  const value = term.outcomes.find(item => item.outcomeId === outcomeId);
  if (!value) return '—';
  return formatPercent(value.successRate, NOT_MEASURED);
}

export function OutcomeComparisonTable({ terms, outcomes }: { terms: TermComparisonRow[]; outcomes: ComparisonOutcome[] }) {
  if (outcomes.length === 0) return null;
  return (
    <Card className="min-w-0 p-5">
      <h2 className="text-base font-bold text-ink">Öğrenme Çıktısı Başarıları</h2>
      <div className="mt-4 overflow-x-auto">
        <table aria-label="Öğrenme çıktısı karşılaştırması" className="w-full min-w-[720px] text-left text-sm">
          <thead>
            <tr className="border-b border-slate-200 text-slate-500">
              <th className="p-3">Çıktı</th>
              <th className="p-3">Sürüm</th>
              {terms.map(term => <th key={term.courseId} className="p-3">{term.termName}</th>)}
            </tr>
          </thead>
          <tbody>
            {outcomes.map(outcome => (
              <tr key={outcome.outcomeId} className="border-b border-slate-100 align-top">
                <td className="p-3">
                  <p className="font-semibold text-ink">{outcome.code}</p>
                  <p className="mt-1 max-w-[360px] text-xs text-slate-500">{outcome.description}</p>
                </td>
                <td className="p-3">{formatNumber(outcome.versionNo)}</td>
                {terms.map(term => <td key={term.courseId} className="p-3">{outcomeText(term, outcome.outcomeId)}</td>)}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </Card>
  );
}

export function DefinitionChanges({ changes }: { changes: OutcomeDefinitionChange[] }) {
  if (changes.length === 0) return null;
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Değişen Tanımlar</h2>
      <div className="mt-4 grid gap-4 lg:grid-cols-2">
        {changes.map(change => (
          <div key={change.code} className="rounded-lg border border-amber-100 bg-amber-50 p-4 text-sm">
            <h3 className="font-semibold text-amber-800">{change.code}</h3>
            <dl className="mt-2 grid gap-2">
              {change.versions.map(version => (
                <div key={version.versionNo}>
                  <dt className="font-semibold text-slate-600">Sürüm {version.versionNo}</dt>
                  <dd className="text-slate-700">{version.description ?? 'Bu sürümde yok'}</dd>
                </div>
              ))}
            </dl>
          </div>
        ))}
      </div>
    </Card>
  );
}
