// Sistem Yöneticisi: yapay zekâ sağlayıcı ayarlarını salt okunur gösterir ve bağlantı testini çalıştırır; anahtar hiçbir zaman gösterilmez.
import { Button } from '../../components/ui/Button';
import { Card } from '../../components/ui/Card';
import { EmptyState, LoadingState } from '../../components/ui/State';
import { useAiConnectionTest, useTechnicalSettings } from '../../hooks/useSystem';

function errorMessage(error: unknown): string {
  return error instanceof Error ? error.message : 'İşlem sırasında hata oluştu.';
}

export function TechnicalSettingsPage() {
  const settings = useTechnicalSettings();
  const test = useAiConnectionTest();

  if (settings.isLoading) return <LoadingState label="Teknik ayarlar yükleniyor..." />;
  if (settings.isError || !settings.data) {
    return (
      <Card className="p-6">
        <EmptyState title="Teknik ayarlar yüklenemedi" description={errorMessage(settings.error)} />
        <div className="flex justify-center pb-4"><Button variant="secondary" onClick={() => void settings.refetch()}>Tekrar Dene</Button></div>
      </Card>
    );
  }

  const data = settings.data;
  return (
    <div className="grid gap-6">
      <div>
        <h1 className="text-2xl font-semibold text-ink">Teknik Ayarlar</h1>
        <p className="mt-1 text-sm text-slate-500">Yapay zekâ sağlayıcı ayarları salt okunurdur. Anahtar sunucu ortamında tutulur ve burada gösterilmez.</p>
      </div>
      <Card className="p-6">
        <dl className="grid gap-4 text-sm sm:grid-cols-2">
          <div><dt className="text-slate-500">Sağlayıcı</dt><dd className="font-semibold text-ink">{data.provider ?? 'Tanımlı değil'}</dd></div>
          <div><dt className="text-slate-500">Model</dt><dd className="font-semibold text-ink">{data.model}</dd></div>
          <div><dt className="text-slate-500">Yedek model</dt><dd className="font-semibold text-ink">{data.fallbackModel ?? 'Tanımlı değil'}</dd></div>
          <div><dt className="text-slate-500">API anahtarı tanımlı mı?</dt><dd className="font-semibold text-ink" data-testid="key-configured">{data.keyConfigured ? 'Evet' : 'Hayır'}</dd></div>
        </dl>
      </Card>
      <Card className="p-6">
        <h2 className="text-lg font-semibold text-ink">Bağlantıyı test et</h2>
        <p className="mt-1 text-sm text-slate-500">Sağlayıcıya anlamsız tek kelimelik bir istek gönderilir; öğrenci veya ders verisi iletilmez.</p>
        <div className="mt-4"><Button onClick={() => test.mutate()} disabled={test.isPending}>{test.isPending ? 'Test ediliyor...' : 'Bağlantıyı Test Et'}</Button></div>
        {test.data ? (
          <p className={`mt-4 rounded-lg border p-3 text-sm ${test.data.success ? 'border-emerald-200 bg-emerald-50 text-emerald-800' : 'border-red-100 bg-red-50 text-red-700'}`} role="status">
            {test.data.success ? 'Başarılı' : 'Başarısız'} · {test.data.model} · {test.data.elapsedMilliseconds} ms — {test.data.message}
          </p>
        ) : null}
        {test.isError ? <p className="mt-4 rounded-lg border border-red-100 bg-red-50 p-3 text-sm text-red-700" role="alert">{errorMessage(test.error)}</p> : null}
      </Card>
    </div>
  );
}
