// Yönetim Paneli: rol kapsamlı sekmeleri (Şifre, Kullanıcı, Notlandırma, Optik Form, Bölümler ve Dönemler) yatay sekmelerle sunar.
import { useEffect } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import { canAccessManagement, canManageFaculty, isDepartmentHead } from '../../app/permissions';
import { Tabs } from '../../components/ui/Tabs';
import { authStore } from '../../services/authStore';
import { AuditPage } from './AuditPage';
import { ResetPanel } from './AdminResetPanel';
import { UsersPanel } from './AdminUsersPanel';
import { DepartmentsPanel } from './DepartmentsPanel';
import { GradingPanel } from './GradingPanel';
import { OpticalFormPanel } from './OpticalFormPanel';

interface PanelTab {
  value: string;
  label: string;
  deanOnly: boolean;
  managementOnly?: boolean;
}

const PANEL_TABS: PanelTab[] = [
  { value: 'sifre', label: 'Şifre Sıfırlama', deanOnly: false },
  { value: 'kullanici', label: 'Kullanıcı İşlemleri', deanOnly: false },
  { value: 'notlandirma', label: 'Notlandırma Yönetmeliği', deanOnly: true },
  { value: 'optik', label: 'Optik Form Ayarları', deanOnly: true },
  { value: 'bolum', label: 'Bölümler ve Dönemler', deanOnly: true },
  { value: 'denetim', label: 'Denetim Kaydı', deanOnly: false, managementOnly: true },
];

export function AdminPage() {
  const [params, setParams] = useSearchParams();
  const user = authStore.getUser();
  const isDean = canManageFaculty(user);
  const isManagement = canAccessManagement(user);
  const allowedTabs = PANEL_TABS.filter(tab => (isDean || !tab.deanOnly) && (isManagement || !tab.managementOnly));
  const requested = params.get('sekme');
  const panel = allowedTabs.some(tab => tab.value === requested) ? (requested as string) : allowedTabs[0].value;

  useEffect(() => {
    if (requested !== null && requested !== panel) setParams({ sekme: panel }, { replace: true });
  }, [requested, panel, setParams]);

  function changePanel(value: string) {
    setParams({ sekme: value }, { replace: true });
  }

  return (
    <div className="grid gap-6">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="text-2xl font-semibold text-ink">Yönetim Paneli</h1>
          <p className="mt-1 text-sm text-slate-500">Sistemi teknik ekibe ihtiyaç duymadan yönetin.</p>
        </div>
        {isDepartmentHead(user) ? (
          <Link
            to="/yonetim/bologna"
            className="inline-flex min-h-10 items-center rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-semibold text-slate-700 hover:border-brand-500 hover:text-brand-700"
          >
            Bologna İçe Aktarma
          </Link>
        ) : null}
      </div>
      <Tabs items={allowedTabs} value={panel} onChange={changePanel} label="Yönetim sekmeleri" />
      <div>
        {panel === 'sifre' ? <ResetPanel /> : null}
        {panel === 'kullanici' ? <UsersPanel /> : null}
        {panel === 'notlandirma' ? <GradingPanel /> : null}
        {panel === 'optik' ? <OpticalFormPanel /> : null}
        {panel === 'bolum' ? <DepartmentsPanel /> : null}
        {panel === 'denetim' ? <AuditPage /> : null}
      </div>
    </div>
  );
}
