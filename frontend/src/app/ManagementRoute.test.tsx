/* Yönetim rotası erişimini ve rol rozeti metinlerini doğrular. */
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it } from 'vitest';
import { authStore } from '../services/authStore';
import { ManagementRoute } from './ManagementRoute';
import { dean, head, instructor, makeUser } from '../test/authUsers';
import type { AuthUser } from '../types/api';
import { canAccessManagement, roleBadge } from './permissions';

function signIn(user: AuthUser) {
  authStore.setSession('token', user);
}

function renderAt(path: string) {
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route path="/dashboard" element={<p>Ders Panosu Sayfası</p>} />
        <Route path="/login" element={<p>Giriş Sayfası</p>} />
        <Route path="/yonetim" element={<ManagementRoute><p>Yönetim İçeriği</p></ManagementRoute>} />
      </Routes>
    </MemoryRouter>,
  );
}

afterEach(() => authStore.clear());

describe('permissions', () => {
  it('K19_UnauthorizedUserRedirectedFromManagementPanel', () => {
    signIn(instructor());
    renderAt('/yonetim');
    expect(screen.getByText('Ders Panosu Sayfası')).toBeInTheDocument();
    expect(screen.queryByText('Yönetim İçeriği')).not.toBeInTheDocument();
  });

  it('K19_ManagementRoleSeesManagementPanel', () => {
    signIn(dean({ roles: ['Dean', 'Instructor'] }));
    renderAt('/yonetim');
    expect(screen.getByText('Yönetim İçeriği')).toBeInTheDocument();
  });

  it('K19_UnauthenticatedUserRedirectedToLogin', () => {
    renderAt('/yonetim');
    expect(screen.getByText('Giriş Sayfası')).toBeInTheDocument();
  });

  it('R_FOTO_11_RoleBadgeTexts', () => {
    expect(roleBadge(dean())).toBe('Dekanlık');
    expect(roleBadge(dean({ roles: ['Dean', 'Instructor'] }))).toBe('Dekanlık + Öğretim Elemanı');
    expect(roleBadge(instructor())).toBe('Öğretim Elemanı');
    expect(roleBadge(head())).toBe('Bölüm Başkanı');
    expect(roleBadge(makeUser())).toBe('Rolsüz');
    expect(canAccessManagement(dean())).toBe(true);
    expect(canAccessManagement(head())).toBe(true);
    expect(canAccessManagement(instructor())).toBe(false);
    expect(canAccessManagement(undefined)).toBe(false);
  });
});
