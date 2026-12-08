/* Yönetim Paneli yatay sekmelerini, URL üzerinden seçimi ve şifre sıfırlama alt sekmelerini doğrular. */
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import * as adminApi from '../../services/adminApi';
import { authStore } from '../../services/authStore';
import * as organizationApi from '../../services/organizationApi';
import * as templateApi from '../../services/opticalTemplateApi';
import { dean, head } from '../../test/authUsers';
import { AdminPage } from './AdminPage';

vi.mock('../../services/adminApi', () => ({
  getResetRequests: vi.fn(),
  approveResetRequest: vi.fn(),
  rejectResetRequest: vi.fn(),
  getManagedUsers: vi.fn(),
  getGradingPolicy: vi.fn(),
  updateGradingPolicy: vi.fn(),
}));
vi.mock('../../services/organizationApi', () => ({
  getOrganization: vi.fn(),
  createAcademicYear: vi.fn(),
  createTerm: vi.fn(),
  changeTermStatus: vi.fn(),
  createDepartment: vi.fn(),
  renameDepartment: vi.fn(),
  assignDepartmentHead: vi.fn(),
  removeDepartmentHead: vi.fn(),
  grantDean: vi.fn(),
  revokeDean: vi.fn(),
}));
vi.mock('../../services/opticalTemplateApi', () => ({ getOpticalTemplates: vi.fn() }));

function renderPage(path = '/yonetim') {
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  const view = render(
    <QueryClientProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <AdminPage />
      </MemoryRouter>
    </QueryClientProvider>,
  );
  return { ...view, client };
}

beforeEach(() => {
  vi.resetAllMocks();
  authStore.setSession('token', dean());
  vi.mocked(organizationApi.getOrganization).mockResolvedValue({ faculties: [] });
  vi.mocked(adminApi.getResetRequests).mockResolvedValue([]);
  vi.mocked(adminApi.getManagedUsers).mockResolvedValue([]);
  vi.mocked(templateApi.getOpticalTemplates).mockResolvedValue([]);
});

describe('AdminPage', () => {
  it('K19_ManagementSeesSixTabsInOrder', async () => {
    renderPage();
    const list = screen.getByRole('tablist', { name: 'Yönetim sekmeleri' });
    const labels = Array.from(list.querySelectorAll('[role="tab"]')).map(tab => tab.textContent);
    expect(labels).toEqual(['Şifre Sıfırlama', 'Kullanıcı İşlemleri', 'Notlandırma Yönetmeliği', 'Optik Form Ayarları', 'Bölümler ve Dönemler', 'Denetim Kaydı']);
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

  it('R20_1_ApprovalShowsTemporaryPasswordOnceAndCopiesIt', async () => {
    const user = userEvent.setup();
    const writeText = vi.spyOn(navigator.clipboard, 'writeText');
    const request = {
      id: 'r1',
      userId: 'u1',
      displayName: 'Kurgu Örnekoğlu',
      username: 'kurgu.ornekoglu@sds.local',
      status: 'Pending' as const,
      requestedAt: '2026-12-08T09:00:00Z',
      processedAt: null,
    };
    vi.mocked(adminApi.getResetRequests).mockResolvedValue([request]);
    vi.mocked(adminApi.approveResetRequest).mockResolvedValue({
      request: { ...request, status: 'Approved' },
      temporaryPassword: 'Gecici-Sifre-123',
    });
    const { client } = renderPage();

    await user.click(await screen.findByRole('button', { name: 'Onayla' }));

    const dialog = await screen.findByRole('dialog', { name: 'Geçici şifre' });
    expect(dialog).toHaveTextContent('kurgu.ornekoglu@sds.local');
    expect(dialog).toHaveTextContent('Gecici-Sifre-123');
    expect(dialog).toHaveTextContent('Bu şifre bir daha gösterilmeyecek');
    await user.click(screen.getByRole('button', { name: 'Kopyala' }));
    expect(writeText).toHaveBeenCalledWith('Gecici-Sifre-123');
    expect(await screen.findByText('Şifre kopyalandı.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Kapat' }));

    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    expect(screen.queryByText('Gecici-Sifre-123')).not.toBeInTheDocument();
    await waitFor(() => expect(client.getMutationCache().getAll()).toHaveLength(0));
  });

  it('K19_AdminTabsAreRoleScoped', async () => {
    authStore.setSession('token', head());
    renderPage();
    const list = screen.getByRole('tablist', { name: 'Yönetim sekmeleri' });
    const labels = Array.from(list.querySelectorAll('[role="tab"]')).map(tab => tab.textContent);
    expect(labels).toEqual(['Şifre Sıfırlama', 'Kullanıcı İşlemleri', 'Denetim Kaydı']);
    expect(await screen.findByText('Bu filtrede talep bulunamadı.')).toBeInTheDocument();
  });

  it('K19_UnauthorizedTabRedirectsToAllowedTab', async () => {
    authStore.setSession('token', head());
    renderPage('/yonetim?sekme=optik');
    expect(await screen.findByRole('tab', { name: 'Şifre Sıfırlama' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.queryByRole('tab', { name: 'Optik Form Ayarları' })).not.toBeInTheDocument();
  });

  it('K19_DeanSeesDepartmentsAndTermsTab', async () => {
    renderPage('/yonetim?sekme=bolum');
    expect(await screen.findByText('Fakülte bulunamadı')).toBeInTheDocument();
  });

  it('K19_LastDeanRevokeShowsBackendMessage', async () => {
    const user = userEvent.setup();
    vi.mocked(organizationApi.getOrganization).mockResolvedValue({
      faculties: [{ id: 'f1', name: 'Teknoloji Fakültesi', deans: [{ userId: 'u1', displayName: 'Tek Dekan' }], departments: [], academicYears: [] }],
    });
    vi.mocked(organizationApi.revokeDean).mockRejectedValue(new Error('Fakültenin son Dekanlığı kaldırılamaz.'));
    renderPage('/yonetim?sekme=bolum');
    await user.click(await screen.findByRole('button', { name: 'Dekanlığı Al' }));
    expect(await screen.findByText('Fakültenin son Dekanlığı kaldırılamaz.')).toBeInTheDocument();
  });

  it('Y2_10_ManagementReachesBolognaImportFromPanel', async () => {
    authStore.setSession('token', head());
    renderPage();
    expect(screen.getByRole('link', { name: 'Bologna İçe Aktarma' })).toHaveAttribute('href', '/yonetim/bologna');
    expect(await screen.findByText('Bu filtrede talep bulunamadı.')).toBeInTheDocument();
  });
});
