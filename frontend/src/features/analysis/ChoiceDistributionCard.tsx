// Şık seçim dağılımını, üst ve alt grup sayılarını ve çeldirici işaretlerini gösterir.
import { Badge } from '../../components/ui/Badge';
import { Card } from '../../components/ui/Card';
import { EmptyState } from '../../components/ui/State';
import type { BookletChoiceBreakdown, Choice, ChoiceDistribution } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function ChoiceDistributionCard({ items }: { items: ChoiceDistribution[] }) {
  return (
    <Card tourId="choice-distribution" className="p-5">
      <h2 className="text-base font-bold text-ink">Şık Bazlı Seçenek Dağılımı</h2>
      <p className="mt-1 text-sm text-slate-500">İşlevsiz: yanlış şık hiç ya da çok az seçilmiş. İncelenmeli: yanlış şıkkı üst grup alt gruptan çok seçmiş.</p>
      {items.some(isMerged) && <p className="mt-1 text-sm text-slate-500">Birden fazla kitapçığı olan sorularda tüm kitapçıkların öğrencileri referans kitapçığın şık harfleriyle tek satırda sayılır; kitapçık bazlı döküm satırın altındaki bölümde açılır.</p>}
      {items.length === 0 && <EmptyState title="Şık dağılımı yok" description="Bu sınav için seçenek verisi bulunmuyor." />}
      <div className="mt-5 flex gap-4 overflow-x-auto pb-3">
        {items.map(item => (
          <div className="min-w-[250px] rounded-lg border border-slate-200 p-3" key={`${item.bookletCode}-${item.questionNumber}`}>
            <p className="mb-3 text-sm font-bold text-ink">{isMerged(item) ? `S${item.questionNumber} · Tüm kitapçıklar (${item.bookletCode} şıklarıyla)` : `S${item.questionNumber} · ${item.bookletCode} Kitapçığı`}</p>
            {item.choices.map(choice => <ChoiceRow key={choice.option} choice={choice} />)}
            <p className="mt-2 text-xs text-slate-500">Boş: {formatNumber(item.blankCount)}</p>
            {item.groupNote && <p className="mt-1 text-xs text-amber-700">Grup karşılaştırması: {item.groupNote}</p>}
            {isMerged(item) && <BreakdownDetails item={item} />}
          </div>
        ))}
      </div>
    </Card>
  );
}

function isMerged(item: ChoiceDistribution): boolean {
  return (item.booklets?.length ?? 0) > 1;
}

function BreakdownDetails({ item }: { item: ChoiceDistribution }) {
  return (
    <details className="mt-3 rounded-lg border border-slate-100 bg-slate-50 p-2 text-xs text-slate-600">
      <summary className="cursor-pointer font-semibold text-slate-700">Kitapçık bazlı döküm (S{item.questionNumber})</summary>
      <div className="mt-2 grid gap-2">
        {item.booklets?.map(booklet => <BreakdownRow key={booklet.bookletCode} booklet={booklet} />)}
      </div>
    </details>
  );
}

function BreakdownRow({ booklet }: { booklet: BookletChoiceBreakdown }) {
  return (
    <div>
      <p className="font-semibold text-slate-700">{booklet.bookletCode} kitapçığı · soru {booklet.bookletQuestionNumber} · {formatNumber(booklet.participatingCount)} öğrenci</p>
      <p>
        {booklet.choices.map(choice => (
          <span key={choice.option} className={choice.isCorrect ? 'mr-2 font-bold text-emerald-600' : 'mr-2'}>{choice.option}: {formatNumber(choice.count)}</span>
        ))}
        <span>Boş: {formatNumber(booklet.blankCount)}</span>
      </p>
    </div>
  );
}

function ChoiceRow({ choice }: { choice: Choice }) {
  const hasGroups = choice.upperGroupCount !== null && choice.upperGroupCount !== undefined;
  return (
    <div className="mb-2">
      <div className="flex justify-between text-xs">
        <span className={choice.isCorrect ? 'font-bold text-emerald-600' : 'text-slate-600'}>{choice.option}</span>
        <span>{formatNumber(choice.count)} ({formatPercent(choice.percentage)})</span>
      </div>
      <div className="mt-1 h-2 rounded-full bg-slate-100">
        <div className={choice.isCorrect ? 'h-2 rounded-full bg-emerald-500' : 'h-2 rounded-full bg-blue-400'} style={{ width: `${choice.percentage}%` }} />
      </div>
      {hasGroups && <p className="mt-1 text-xs text-slate-500">Üst grup: {formatNumber(choice.upperGroupCount)} · Alt grup: {formatNumber(choice.lowerGroupCount)}</p>}
      {(choice.isNonFunctional || choice.needsReview) && (
        <div className="mt-1 flex flex-wrap gap-1">
          {choice.isNonFunctional && <Badge>İşlevsiz</Badge>}
          {choice.needsReview && <Badge tone="warning">İncelenmeli</Badge>}
        </div>
      )}
    </div>
  );
}
