// Onaylanan şifre sıfırlama talebinin geçici şifresini tek seferlik bir pencerede gösterir.
import { useState } from 'react';
import { Copy } from 'lucide-react';
import { Button } from '../../components/ui/Button';
import { Modal } from '../../components/ui/Modal';

interface TemporaryPasswordDialogProps {
  username: string;
  temporaryPassword: string;
  onClose: () => void;
}

export function TemporaryPasswordDialog({ username, temporaryPassword, onClose }: TemporaryPasswordDialogProps) {
  const [copyStatus, setCopyStatus] = useState<'idle' | 'copied' | 'failed'>('idle');

  async function copy() {
    try {
      await navigator.clipboard.writeText(temporaryPassword);
      setCopyStatus('copied');
    } catch {
      setCopyStatus('failed');
    }
  }

  return (
    <Modal open title="Geçici şifre" onClose={onClose}>
      <div className="grid gap-4">
        <dl className="grid gap-3 text-sm">
          <div>
            <dt className="text-slate-500">Kullanıcı adı</dt>
            <dd className="break-all font-semibold text-ink">{username}</dd>
          </div>
          <div>
            <dt className="text-slate-500">Geçici şifre</dt>
            <dd><code className="break-all text-base font-semibold text-ink">{temporaryPassword}</code></dd>
          </div>
        </dl>
        <p className="rounded-lg border border-amber-200 bg-amber-50 p-3 text-sm text-amber-800">
          Bu şifre bir daha gösterilmeyecek; kullanıcıya iletin, ilk girişte değiştirmesi istenecek.
        </p>
        <p className="text-sm text-slate-600" role="status">
          {copyStatus === 'copied' ? 'Şifre kopyalandı.' : null}
          {copyStatus === 'failed' ? 'Kopyalanamadı; şifreyi seçip elle kopyalayın.' : null}
        </p>
        <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
          <Button variant="secondary" onClick={onClose}>Kapat</Button>
          <Button onClick={copy}><Copy size={16} aria-hidden="true" /> Kopyala</Button>
        </div>
      </div>
    </Modal>
  );
}
