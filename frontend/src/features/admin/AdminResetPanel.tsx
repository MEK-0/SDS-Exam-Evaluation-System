// Şifre sıfırlama taleplerini Bekleyenler/Onaylananlar/Reddedilenler alt sekmeleriyle listeler.
import { useSearchParams } from 'react-router-dom';
import { Card } from '../../components/ui/Card';
import { Button } from '../../components/ui/Button';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { Tabs } from '../../components/ui/Tabs';
import { useResetRequests, useResolveResetRequest } from '../../hooks/useAdmin';
import { ErrorText } from './ErrorText';
import { TemporaryPasswordDialog } from './TemporaryPasswordDialog';

const STATUS_TABS = [
  { value: 'Pending', label: 'Bekleyenler' },
  { value: 'Approved', label: 'Onaylananlar' },
  { value: 'Rejected', label: 'Reddedilenler' },
];

export function ResetPanel() {
  const [params, setParams] = useSearchParams();
  const requested = params.get('durum');
  const status = STATUS_TABS.some(tab => tab.value === requested) ? (requested as string) : 'Pending';
  const requests = useResetRequests(status);
  const { approve, reject } = useResolveResetRequest();

  function changeStatus(value: string) {
    const next = new URLSearchParams(params);
    next.set('durum', value);
    setParams(next, { replace: true });
  }

  return (
    <Card>
      <div className="grid gap-4 border-b border-slate-200 p-5">
        <div>
          <h2 className="font-bold text-ink">Şifre Sıfırlama Talepleri</h2>
          <p className="mt-1 text-sm text-slate-500">Talepleri güvenli geçici parola ile sonuçlandırın.</p>
        </div>
        <Tabs items={STATUS_TABS} value={status} onChange={changeStatus} label="Talep durumu" variant="sub" />
      </div>
      {requests.isLoading ? <LoadingState label="Talepler yükleniyor..." /> : null}
      {requests.isError ? (
        <div>
          <ErrorText error={requests.error} />
          <div className="px-5 pb-5"><Button variant="secondary" onClick={() => requests.refetch()}>Tekrar Dene</Button></div>
        </div>
      ) : null}
      {requests.data && requests.data.length === 0 ? <EmptyState title="Bu filtrede talep bulunamadı." description="Seçili durumda şifre sıfırlama talebi yok." /> : null}
      {requests.data && requests.data.length > 0 ? (
        <div className="divide-y divide-slate-100">
          {requests.data.map(item => (
            <div className="flex flex-col gap-3 p-5 sm:flex-row sm:items-center sm:justify-between" key={item.id}>
              <div>
                <p className="font-semibold text-ink">{item.displayName}</p>
                <p className="text-sm text-slate-500">{item.username} · {new Date(item.requestedAt).toLocaleString('tr-TR')}</p>
              </div>
              {status === 'Pending' ? (
                <div className="flex gap-2">
                  <Button onClick={() => approve.mutate(item.id)} disabled={approve.isPending}>Onayla</Button>
                  <Button variant="secondary" onClick={() => reject.mutate(item.id)} disabled={reject.isPending}>Reddet</Button>
                </div>
              ) : null}
            </div>
          ))}
        </div>
      ) : null}
      {approve.data ? (
        <TemporaryPasswordDialog
          username={approve.data.request.username}
          temporaryPassword={approve.data.temporaryPassword}
          onClose={() => approve.reset()}
        />
      ) : null}
    </Card>
  );
}
