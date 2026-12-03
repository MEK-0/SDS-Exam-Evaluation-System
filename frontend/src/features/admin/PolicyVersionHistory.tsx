// Fakülte not kuralının sürüm geçmişini tablo olarak gösterir.
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useGradingPolicyVersions } from '../../hooks/useAdmin';
import { ErrorText } from './ErrorText';
import { MAKE_UP_POLICY_LABELS } from './gradingPolicy';

const COLUMNS = ['Sürüm', 'Yürürlük', 'Vize / Final', 'Bütünleme', 'Tarih', 'Kaydeden', 'Gerekçe'];

export function PolicyVersionHistory({ facultyId }: { facultyId: string | undefined }) {
  const versions = useGradingPolicyVersions(facultyId);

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
      {versions.data && versions.data.length === 0 ? <EmptyState title="Sürüm yok." description="Henüz kaydedilmiş bir not kuralı sürümü bulunmuyor." /> : null}
      {versions.data && versions.data.length > 0 ? (
        <div className="mt-4 overflow-x-auto rounded-xl border border-slate-200">
          <table className="w-full min-w-[760px] text-left text-sm">
            <thead className="bg-amber-50 text-xs text-slate-700">
              <tr>{COLUMNS.map(column => <th key={column} className="px-4 py-3">{column}</th>)}</tr>
            </thead>
            <tbody>
              {versions.data.map(item => (
                <tr key={item.id} className="border-t border-slate-100 align-top">
                  <td className="px-4 py-3 font-semibold text-ink">{item.versionNo}</td>
                  <td className="px-4 py-3">{item.effectiveTermName || '—'}</td>
                  <td className="px-4 py-3">%{item.midtermWeight} / %{item.finalWeight}</td>
                  <td className="px-4 py-3">{MAKE_UP_POLICY_LABELS[item.makeUpPolicy]}</td>
                  <td className="px-4 py-3">{new Date(item.updatedAt).toLocaleDateString('tr-TR')}</td>
                  <td className="px-4 py-3">{item.createdByName || '—'}</td>
                  <td className="px-4 py-3 text-slate-600">{item.reason || '—'}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      ) : null}
    </Card>
  );
}
