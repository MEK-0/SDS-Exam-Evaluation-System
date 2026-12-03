/* Cevap anahtarının değişmez sürüm geçmişi panelini sunar. */
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAnswerKeyVersions } from '../../hooks/useExams';
import { formatPoint } from './answerKeyState';

const COLUMNS = ['Sürüm', 'Durum', 'Soru', 'Maks. puan', 'Tarih', 'Kaydeden'];

export function AnswerKeyVersionHistory({ examId }: { examId: string }) {
  const versions = useAnswerKeyVersions(examId);

  return (
    <Card className="p-5 sm:p-6">
      <h2 className="text-lg font-semibold text-ink">Sürüm Geçmişi</h2>
      {versions.isLoading ? <LoadingState label="Sürüm geçmişi yükleniyor..." /> : null}
      {versions.isError ? (
        <div className="mt-4">
          <p role="alert" className="text-sm text-red-700">{versions.error instanceof Error ? versions.error.message : 'Sürüm geçmişi alınamadı.'}</p>
          <Button variant="secondary" className="mt-3" onClick={() => versions.refetch()}>Tekrar Dene</Button>
        </div>
      ) : null}
      {versions.data && versions.data.length === 0 ? <EmptyState title="Sürüm yok." description="Cevap anahtarı kaydedildiğinde sürümler burada listelenir." /> : null}
      {versions.data && versions.data.length > 0 ? (
        <div className="mt-4 overflow-x-auto rounded-xl border border-slate-200">
          <table className="w-full min-w-[640px] text-left text-sm">
            <thead className="bg-amber-50 text-xs text-slate-700">
              <tr>{COLUMNS.map(column => <th key={column} className="px-4 py-3">{column}</th>)}</tr>
            </thead>
            <tbody>
              {versions.data.map(item => (
                <tr key={item.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-semibold text-ink">
                    {item.versionNo}
                    {item.isCurrent ? <span className="ml-2"><Badge tone="success">Güncel</Badge></span> : null}
                  </td>
                  <td className="px-4 py-3">{item.status === 'Validated' ? 'Doğrulandı' : 'Taslak'}</td>
                  <td className="px-4 py-3">{item.questionCount}</td>
                  <td className="px-4 py-3">{formatPoint(item.maximumScore)}</td>
                  <td className="px-4 py-3">{new Date(item.createdAt).toLocaleString('tr-TR')}</td>
                  <td className="px-4 py-3">{item.createdByName || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </Card>
  );
}
