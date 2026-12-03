// Seçili optik şablonun değişmez sürümlerini tablo olarak gösterir.
import { Badge } from '../../components/ui/Badge';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useOpticalTemplateVersions } from '../../hooks/useOpticalTemplates';
import { ErrorText } from './ErrorText';

const COLUMNS = ['Sürüm', 'Tarih', 'Kaydeden', 'Cevap sütunları'];

export function OpticalTemplateHistory({ templateId, currentVersionNo }: { templateId: string; currentVersionNo: number }) {
  const versions = useOpticalTemplateVersions(templateId);

  return (
    <Card className="p-5">
      <h3 className="text-lg font-semibold text-ink">Sürüm geçmişi</h3>
      {versions.isLoading ? <LoadingState label="Sürüm geçmişi yükleniyor..." /> : null}
      {versions.isError ? (
        <>
          <ErrorText error={versions.error} />
          <div className="px-5"><Button variant="secondary" onClick={() => versions.refetch()}>Tekrar Dene</Button></div>
        </>
      ) : null}
      {versions.data && versions.data.length === 0 ? <EmptyState title="Sürüm yok." description="Bu şablon için kayıtlı sürüm bulunmuyor." /> : null}
      {versions.data && versions.data.length > 0 ? (
        <div className="mt-4 overflow-x-auto rounded-xl border border-slate-200">
          <table className="w-full min-w-[520px] text-left text-sm">
            <thead className="bg-amber-50 text-xs text-slate-700">
              <tr>{COLUMNS.map(column => <th key={column} className="px-4 py-3">{column}</th>)}</tr>
            </thead>
            <tbody>
              {versions.data.map(item => (
                <tr key={item.id} className="border-t border-slate-100">
                  <td className="px-4 py-3 font-semibold text-ink">
                    {item.versionNo}
                    {item.versionNo === currentVersionNo ? <span className="ml-2"><Badge tone="success">Güncel</Badge></span> : null}
                  </td>
                  <td className="px-4 py-3">{new Date(item.createdAt).toLocaleDateString('tr-TR')}</td>
                  <td className="px-4 py-3">{item.createdByName || '—'}</td>
                  <td className="px-4 py-3">{item.answersStart + 1}–{item.answersStart + item.answersLength}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </Card>
  );
}
