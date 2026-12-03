// Hesabı olmayan koordinatörleri listeler; istenirse hesaplarını açar ve geçici şifreyi yalnız bir kez gösterir.
import { useState } from 'react';
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useCreateCoordinatorAccounts, useMissingCoordinators } from '../../hooks/useBologna';
import type { CoordinatorAccountsResult, MissingCoordinator } from '../../types/api';
import { ErrorBox, SuccessBox, WarningBox } from './Messages';

export function CoordinatorAccountsCard({ departmentId }: { departmentId: string }) {
  const missing = useMissingCoordinators(departmentId);
  const create = useCreateCoordinatorAccounts(departmentId);
  const [enabled, setEnabled] = useState(false);
  const [excluded, setExcluded] = useState<string[]>([]);
  const [result, setResult] = useState<CoordinatorAccountsResult | null>(null);
  const list = missing.data ?? [];
  const usernames = list.map(item => item.username).filter(username => !excluded.includes(username));

  const submit = () => {
    setResult(null);
    create.mutate(usernames, {
      onSuccess: data => {
        setResult(data);
        setEnabled(false);
        create.reset();
      },
    });
  };

  const toggle = (username: string) => setExcluded(current => current.includes(username)
    ? current.filter(item => item !== username)
    : [...current, username]);

  return (
    <Card className="grid gap-4 p-5 sm:p-6">
      <div>
        <h2 className="text-lg font-semibold text-ink">2. Koordinatör hesapları</h2>
        <p className="mt-1 text-sm text-slate-500">Katalogdaki koordinatörlerden sistemde hesabı olmayanlar.</p>
      </div>
      {missing.isLoading && <LoadingState label="Koordinatörler yükleniyor..." />}
      {missing.isError && (
        <div className="grid justify-items-start gap-2">
          <ErrorBox error={missing.error} />
          <Button variant="secondary" onClick={() => void missing.refetch()}>Tekrar Dene</Button>
        </div>
      )}
      {result && <AccountsResult result={result} onDismiss={() => setResult(null)} />}
      {missing.isSuccess && list.length === 0 && (
        <EmptyState title="Eksik koordinatör hesabı yok" description="Katalogdaki koordinatörlerin hesabı var veya katalog henüz boş." />
      )}
      {list.length > 0 && (
        <>
          <p className="text-sm font-semibold text-slate-700">{list.length} koordinatörün hesabı yok.</p>
          <label className="flex items-center gap-2 text-sm text-slate-700">
            <input type="checkbox" className="h-4 w-4 accent-brand-500" checked={enabled} onChange={event => setEnabled(event.target.checked)} />
            Öğretim elemanı hesabı oluştur
          </label>
          <ul className="max-h-80 divide-y divide-slate-100 overflow-y-auto rounded-lg border border-slate-200">
            {list.map(item => (
              <CoordinatorRow
                key={item.username}
                coordinator={item}
                selectable={enabled}
                checked={!excluded.includes(item.username)}
                onToggle={() => toggle(item.username)}
              />
            ))}
          </ul>
          {enabled && (
            <Button className="justify-self-start" onClick={submit} disabled={create.isPending || usernames.length === 0}>
              {create.isPending ? 'Oluşturuluyor...' : `Hesapları Oluştur (${usernames.length})`}
            </Button>
          )}
        </>
      )}
      {create.isError && <ErrorBox error={create.error} />}
    </Card>
  );
}

interface CoordinatorRowProps {
  coordinator: MissingCoordinator;
  selectable: boolean;
  checked: boolean;
  onToggle: () => void;
}

function CoordinatorRow({ coordinator, selectable, checked, onToggle }: CoordinatorRowProps) {
  return (
    <li className="flex items-start gap-3 p-3 text-sm">
      {selectable && (
        <input
          type="checkbox"
          className="mt-1 h-4 w-4 accent-brand-500"
          checked={checked}
          onChange={onToggle}
          aria-label={`${coordinator.displayName} seç`}
        />
      )}
      <div className="min-w-0">
        <p className="font-semibold text-ink">{coordinator.displayName}</p>
        <p className="break-all text-slate-500">{coordinator.username}</p>
        <p className="break-words text-xs text-slate-400">Dersler: {coordinator.courseCodes.join(', ')}</p>
      </div>
    </li>
  );
}

function AccountsResult({ result, onDismiss }: { result: CoordinatorAccountsResult; onDismiss: () => void }) {
  return (
    <div className="grid gap-3">
      <SuccessBox>
        {result.created.length} hesap oluşturuldu, {result.linkedExisting.length} mevcut hesap bağlandı; {result.linkedCourseCount} katalog
        dersine koordinatör atandı.
      </SuccessBox>
      {result.passwordDelivery === 'File' && result.created.length > 0 && (
        <WarningBox>Geçici şifreler sunucudaki geliştirme şifre dosyasına yazıldı; ekranda gösterilmez.</WarningBox>
      )}
      {result.passwordDelivery === 'Response' && result.created.length > 0 && (
        <WarningBox>
          <p className="font-semibold">Geçici şifreler yalnız şimdi gösterilir. Kapatmadan veya sayfadan ayrılmadan güvenli biçimde iletin.</p>
          <ul className="mt-2 grid gap-2">
            {result.created.map(account => (
              <li key={account.userId} className="break-all">
                {account.displayName} · {account.username} · <code className="font-semibold">{account.temporaryPassword}</code>
              </li>
            ))}
          </ul>
          <Button variant="secondary" className="mt-3" onClick={onDismiss}>Şifreleri Kapat</Button>
        </WarningBox>
      )}
    </div>
  );
}
