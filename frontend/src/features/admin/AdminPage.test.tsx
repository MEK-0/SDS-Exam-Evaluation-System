/* Yönetim Paneli yatay sekmelerini, URL üzerinden seçimi ve şifre sıfırlama alt sekmelerini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as adminApi from '../../services/adminApi';
import * as templateApi from '../../services/opticalTemplateApi';
import { AdminPage } from './AdminPage';

vi.mock('../../services/adminApi', () => ({
  getResetRequests: vi.fn(),
  approveResetRequest: vi.fn(),
  rejectResetRequest: vi.fn(),
  getManagedUsers: vi.fn(),
  getGradingPolicy: vi.fn(),
  updateGradingPolicy: vi.fn(),
}));
vi.mock('../../services/opticalTemplateApi', () => ({ getOpticalTemplates: vi.fn() }));

function renderPage(path = '/yonetim') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <AdminPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

beforeEach(() => {
  vi.resetAllMocks();
  vi.mocked(adminApi.getResetRequests).mockResolvedValue([]);
  vi.mocked(adminApi.getManagedUsers).mockResolvedValue([]);
  vi.mocked(templateApi.getOpticalTemplates).mockResolvedValue([]);
});

describe('AdminPage', () => {
  it('K19_ManagementSeesFourTabsInOrder', async () => {
    renderPage();
    const list = screen.getByRole('tablist', { name: 'Yönetim sekmeleri' });
    const labels = Array.from(list.querySelectorAll('[role="tab"]')).map(tab => tab.textContent);
    expect(labels).toEqual(['Şifre Sıfırlama', 'Kullanıcı İşlemleri', 'Notlandırma Yönetmeliği', 'Optik Form Ayarları']);
    expect(await screen.findByText('Bu filtrede talep bulunamadı.')).toBeInTheDocument();
  });

  it('K19_SelectedTabIsReadFromUrl', async () => {
    renderPage('/yonetim?sekme=optik');
    expect(await screen.findByRole('tab', { name: 'Optik Form Ayarları' })).toHaveAttribute('aria-selected', 'true');
    expect(await screen.findByText('Kayıtlı optik form yok.')).toBeInTheDocument();
  });

  it('R20_1_ResetSubTabsReplaceSelect', async () => {
    const user = userEvent.setup();
    renderPage();
    expect(await screen.findByRole('tab', { name: 'Bekleyenler' })).toHaveAttribute('aria-selected', 'true');
    await user.click(screen.getByRole('tab', { name: 'Onaylananlar' }));
    expect(screen.getByRole('tab', { name: 'Onaylananlar' })).toHaveAttribute('aria-selected', 'true');
    expect(vi.mocked(adminApi.getResetRequests)).toHaveBeenLastCalledWith('Approved');
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
  });
});
