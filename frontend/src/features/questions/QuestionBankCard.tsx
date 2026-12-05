// Bir sorunun metnini, madde değerlerini, öğrenme çıktılarını ve kullanım geçmişini gösterir.
import { Badge } from '../../components/ui/Badge';
import { Card } from '../../components/ui/Card';
import type { QuestionBankItem, QuestionUsage } from '../../types/api';
import { formatNumber, formatPercent, INSUFFICIENT_DATA } from '../analysis/formatNumber';
import { EXAM_TYPE_LABELS } from '../exams/examTypes';

const HISTORY_COLUMNS = ['Dönem', 'Sınav', 'Tarih', 'Soru', 'Doğru oranı', 'Güçlük (p)', 'Zorluk (1–5)', 'Ayırt edicilik (D)', 'Durum'];

function formatDate(value: string | null): string {
  return value ? new Date(`${value}T00:00:00`).toLocaleDateString('tr-TR') : '—';
}

export function QuestionBankCard({ item }: { item: QuestionBankItem }) {
  const statistics = [
    ['Katılan', formatNumber(item.participatingCount)],
    ['Başarı oranı', formatPercent(item.successRate)],
    ['Doğru oranı', formatPercent(item.correctRate)],
    ['Güçlük (p)', formatNumber(item.difficulty, INSUFFICIENT_DATA)],
    ['Zorluk (1–5)', formatNumber(item.difficultyLevel)],
    ['Ayırt edicilik (D)', formatNumber(item.discrimination, item.discriminationNote ?? INSUFFICIENT_DATA)],
  ];
  const meta = [item.termName, EXAM_TYPE_LABELS[item.examType], item.examDate ? formatDate(item.examDate) : null, `${formatNumber(item.points)} puan`]
    .filter(Boolean)
    .join(' · ');

  return (
    <Card className="min-w-0 p-5">
      <article aria-label={`${item.courseCode} soru ${item.questionNumber}`}>
        <div className="flex flex-wrap items-start justify-between gap-2">
          <div>
            <h2 className="text-base font-bold text-ink">{item.courseCode} · S{item.questionNumber}</h2>
            <p className="mt-1 text-sm text-slate-500">{item.courseName} · {meta}</p>
          </div>
          {item.isCancelled ? <Badge tone="warning">İptal edildi</Badge> : item.cancelledBooklets.length > 0 && (
            <Badge tone="warning">İptal edilen kitapçık: {item.cancelledBooklets.join(', ')}</Badge>
          )}
        </div>
        {item.hasText ? (
          <>
            <p className="mt-4 whitespace-pre-line break-words text-sm text-slate-800">{item.text}</p>
            {item.options.length > 0 && (
              <ul className="mt-3 grid gap-1 text-sm text-slate-700">
                {item.options.map(option => <li key={option.label} className="break-words"><strong>{option.label})</strong> {option.text}</li>)}
              </ul>
            )}
          </>
        ) : <p className="mt-4 text-sm italic text-slate-500">Metin yok</p>}
        <dl className="mt-4 grid grid-cols-2 gap-3 border-t border-slate-100 pt-4 text-sm sm:grid-cols-3 lg:grid-cols-6">
          {statistics.map(([label, value]) => (
            <div key={label}>
              <dt className="text-slate-500">{label}</dt>
              <dd className="mt-1 font-semibold text-ink">{value}</dd>
            </div>
          ))}
        </dl>
        {item.outcomes.length > 0 ? (
          <ul aria-label="Öğrenme çıktıları" className="mt-4 grid gap-1 text-sm text-slate-700">
            {item.outcomes.map(outcome => (
              <li key={outcome.outcomeId}>
                <strong>{outcome.code}</strong> (sürüm {outcome.versionNo}, pay {formatPercent(outcome.sharePercent)}): {outcome.description}
              </li>
            ))}
          </ul>
        ) : <p className="mt-4 text-sm text-slate-500">Öğrenme çıktısı eşleştirilmemiş.</p>}
        {item.history.length > 0 && <UsageHistory history={item.history} />}
      </article>
    </Card>
  );
}

function UsageHistory({ history }: { history: QuestionUsage[] }) {
  return (
    <details className="mt-4 text-sm">
      <summary className="cursor-pointer font-semibold text-brand-700">Kullanım geçmişi ({history.length})</summary>
      <div className="mt-3 overflow-x-auto">
        <table aria-label="Kullanım geçmişi" className="w-full min-w-[760px] text-left">
          <thead>
            <tr className="border-b border-slate-200 text-slate-500">
              {HISTORY_COLUMNS.map(column => <th key={column} className="p-2">{column}</th>)}
            </tr>
          </thead>
          <tbody>
            {history.map(use => (
              <tr key={use.questionId} className="border-b border-slate-100">
                <td className="p-2">{use.termName}</td>
                <td className="p-2">{EXAM_TYPE_LABELS[use.examType]}</td>
                <td className="p-2">{formatDate(use.examDate)}</td>
                <td className="p-2">S{use.questionNumber}</td>
                <td className="p-2">{formatPercent(use.correctRate)}</td>
                <td className="p-2">{formatNumber(use.difficulty, INSUFFICIENT_DATA)}</td>
                <td className="p-2">{formatNumber(use.difficultyLevel)}</td>
                <td className="p-2">{formatNumber(use.discrimination, INSUFFICIENT_DATA)}</td>
                <td className="p-2">{use.isCancelled ? 'İptal edildi' : 'Geçerli'}</td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </details>
  );
}
