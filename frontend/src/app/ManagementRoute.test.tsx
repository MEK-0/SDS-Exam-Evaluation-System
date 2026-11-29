/* Yönetim rotası erişimini ve rol rozeti metinlerini doğrular. */
import { render, screen } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { afterEach, describe, expect, it } from 'vitest';
import { authStore } from '../services/authStore';
import { ManagementRoute } from './ManagementRoute';
import { isManagement, roleBadge } from './permissions';

function signIn(role: string) {
  authStore.setSession('token', { id: 'u1', username: 'u@selcuk.edu.tr', displayName: 'Test Kullanıcı', role, mustChangePassword: false });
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
    signIn('Instructor');
    renderAt('/yonetim');
    expect(screen.getByText('Ders Panosu Sayfası')).toBeInTheDocument();
    expect(screen.queryByText('Yönetim İçeriği')).not.toBeInTheDocument();
  });

  it('K19_ManagementRoleSeesManagementPanel', () => {
    signIn('AdminInstructor');
    renderAt('/yonetim');
    expect(screen.getByText('Yönetim İçeriği')).toBeInTheDocument();
  });

  it('K19_UnauthenticatedUserRedirectedToLogin', () => {
    renderAt('/yonetim');
    expect(screen.getByText('Giriş Sayfası')).toBeInTheDocument();
  });

  it('R_FOTO_11_RoleBadgeTexts', () => {
    expect(roleBadge('Admin')).toBe('Admin');
    expect(roleBadge('AdminInstructor')).toBe('Admin + Öğretim Üyesi');
    expect(roleBadge('Instructor')).toBe('Öğretim Üyesi');
    expect(isManagement('Admin')).toBe(true);
    expect(isManagement('AdminInstructor')).toBe(true);
    expect(isManagement('Instructor')).toBe(false);
    expect(isManagement(undefined)).toBe(false);
  });
});
