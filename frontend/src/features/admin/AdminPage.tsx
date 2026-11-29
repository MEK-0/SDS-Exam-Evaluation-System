// Yönetim Paneli: Şifre Sıfırlama, Kullanıcı İşlemleri, Notlandırma ve Optik Form sekmelerini yatay sekmelerle sunar.
import { useSearchParams } from 'react-router-dom';
import { Tabs } from '../../components/ui/Tabs';
import { ResetPanel } from './AdminResetPanel';
import { UsersPanel } from './AdminUsersPanel';
import { GradingPanel } from './GradingPanel';
import { OpticalFormPanel } from './OpticalFormPanel';

const PANEL_TABS = [
  { value: 'sifre', label: 'Şifre Sıfırlama' },
  { value: 'kullanici', label: 'Kullanıcı İşlemleri' },
  { value: 'notlandirma', label: 'Notlandırma Yönetmeliği' },
  { value: 'optik', label: 'Optik Form Ayarları' },
];

export function AdminPage() {
  const [params, setParams] = useSearchParams();
  const requested = params.get('sekme');
  const panel = PANEL_TABS.some(tab => tab.value === requested) ? (requested as string) : 'sifre';

  function changePanel(value: string) {
    setParams({ sekme: value }, { replace: true });
  }

  return (
    <div className="grid gap-6">
      <div>
        <h1 className="text-2xl font-semibold text-ink">Yönetim Paneli</h1>
        <p className="mt-1 text-sm text-slate-500">Sistemi teknik ekibe ihtiyaç duymadan yönetin.</p>
      </div>
      <Tabs items={PANEL_TABS} value={panel} onChange={changePanel} label="Yönetim sekmeleri" />
      <div>
        {panel === 'sifre' ? <ResetPanel /> : null}
        {panel === 'kullanici' ? <UsersPanel /> : null}
        {panel === 'notlandirma' ? <GradingPanel /> : null}
        {panel === 'optik' ? <OpticalFormPanel /> : null}
      </div>
    </div>
  );
}
