// Şık seçim dağılımını, üst ve alt grup sayılarını ve çeldirici işaretlerini gösterir.
import { Badge } from '../../components/ui/Badge';
import { Card } from '../../components/ui/Card';
import { EmptyState } from '../../components/ui/State';
import type { Choice, ChoiceDistribution } from '../../types/api';
import { formatNumber, formatPercent } from './formatNumber';

export function ChoiceDistributionCard({ items }: { items: ChoiceDistribution[] }) {
  return (
    <Card className="p-5">
      <h2 className="text-base font-bold text-ink">Şık Bazlı Seçenek Dağılımı</h2>
      <p className="mt-1 text-sm text-slate-500">İşlevsiz: yanlış şık hiç ya da çok az seçilmiş. İncelenmeli: yanlış şıkkı üst grup alt gruptan çok seçmiş.</p>
      {items.length === 0 && <EmptyState title="Şık dağılımı yok" description="Bu sınav için seçenek verisi bulunmuyor." />}
      <div className="mt-5 flex gap-4 overflow-x-auto pb-3">
        {items.map(item => (
          <div className="min-w-[250px] rounded-lg border border-slate-200 p-3" key={`${item.bookletCode}-${item.questionNumber}`}>
            <p className="mb-3 text-sm font-bold text-ink">S{item.questionNumber} · {item.bookletCode} Kitapçığı</p>
            {item.choices.map(choice => <ChoiceRow key={choice.option} choice={choice} />)}
            <p className="mt-2 text-xs text-slate-500">Boş: {formatNumber(item.blankCount)}</p>
            {item.groupNote && <p className="mt-1 text-xs text-amber-700">Grup karşılaştırması: {item.groupNote}</p>}
          </div>
        ))}
      </div>
    </Card>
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
