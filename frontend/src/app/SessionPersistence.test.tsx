// Oturumun yenilemede korunmasını ve süresi dolan ya da reddedilen oturumun girişe dönmesini doğrular.
import { act, render, screen } from '@testing-library/react';
import { AxiosError, type AxiosAdapter } from 'axios';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it, vi } from 'vitest';
import { dean } from '../test/authUsers';

const inOneHour = () => new Date(Date.now() + 3_600_000).toISOString();
const oneSecondAgo = () => new Date(Date.now() - 1_000).toISOString();

const unauthorized: AxiosAdapter = config => Promise.reject(new AxiosError('Unauthorized', 'ERR_BAD_REQUEST', config, null, {
  data: null,
  status: 401,
  statusText: 'Unauthorized',
  headers: {},
  config,
}));

async function reload() {
  vi.resetModules();
  const [{ authStore }, { apiClient }, { ProtectedRoute }, { ManagementRoute }] = await Promise.all([
    import('../services/authStore'),
    import('../services/apiClient'),
    import('./ProtectedRoute'),
    import('./ManagementRoute'),
  ]);
  return { authStore, apiClient, ProtectedRoute, ManagementRoute };
}

type App = Awaited<ReturnType<typeof reload>>;

function renderAt(path: string, { ProtectedRoute, ManagementRoute }: App) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/login" element={<p>Giriş Sayfası</p>} />
        <Route path="/dashboard" element={<ProtectedRoute><p>Ders Panosu İçeriği</p></ProtectedRoute>} />
        <Route path="/yonetim" element={<ManagementRoute><p>Yönetim İçeriği</p></ManagementRoute>} />
      </Routes>
    </MemoryRouter>,
  );
}

afterEach(() => sessionStorage.clear());

describe('session persistence', () => {
  it('Session_SurvivesPageReload', async () => {
    (await reload()).authStore.setSession('token', dean(), inOneHour());

    const app = await reload();
    renderAt('/dashboard', app);

    expect(app.authStore.getToken()).toBe('token');
    expect(app.authStore.getUser()).toEqual(dean());
    expect(screen.getByText('Ders Panosu İçeriği')).toBeInTheDocument();
  });

  it('Session_IsKeptOnlyForTheTab', async () => {
    (await reload()).authStore.setSession('token', dean(), inOneHour());

    expect(sessionStorage.length).toBe(1);
    expect(localStorage.length).toBe(0);
  });

  it('Session_ExpiredTokenRedirectsToLoginAfterReload', async () => {
    (await reload()).authStore.setSession('token', dean(), oneSecondAgo());

    const app = await reload();
    renderAt('/dashboard', app);

    expect(screen.getByText('Giriş Sayfası')).toBeInTheDocument();
    expect(app.authStore.getUser()).toBeNull();
    expect(sessionStorage.length).toBe(0);
  });

  it('Session_ExpiredTokenRedirectsFromManagementRoute', async () => {
    (await reload()).authStore.setSession('token', dean(), oneSecondAgo());

    renderAt('/yonetim', await reload());

    expect(screen.getByText('Giriş Sayfası')).toBeInTheDocument();
  });

  it.each(['/dashboard', '/yonetim'])('Session_RejectedTokenRedirectsToLogin %s', async path => {
    const app = await reload();
    app.authStore.setSession('token', dean(), inOneHour());
    renderAt(path, app);

    await act(async () => {
      await app.apiClient.get('/x', { adapter: unauthorized }).catch(() => undefined);
    });

    expect(screen.getByText('Giriş Sayfası')).toBeInTheDocument();
    expect(sessionStorage.length).toBe(0);
  });

  it('Session_LogoutRemovesStoredSession', async () => {
    const { authStore } = await reload();
    authStore.setSession('token', dean(), inOneHour());
    authStore.clear();

    expect((await reload()).authStore.getToken()).toBeNull();
  });
});
