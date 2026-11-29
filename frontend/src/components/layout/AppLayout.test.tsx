/* Header gezinmesini, rol rozetini ve mobil menü davranışını doğrular. */
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it } from 'vitest';
import { authStore } from '../../services/authStore';
import { AppLayout } from './AppLayout';

function signIn(role: string) {
  authStore.setSession('token', { id: 'u1', username: 'u@selcuk.edu.tr', displayName: 'Emre Toplu', role, mustChangePassword: false });
  return render(
    <MemoryRouter>
      <AppLayout><p>İçerik</p></AppLayout>
    </MemoryRouter>,
  );
}

afterEach(() => authStore.clear());

describe('AppLayout', () => {
  it('R_FOTO_11_HeaderShowsRoleBadge', () => {
    signIn('AdminInstructor');
    expect(screen.getByTestId('role-badge')).toHaveTextContent('Admin + Öğretim Üyesi');
  });

  it('K19_ManagementUserSeesPanelLinks', () => {
    signIn('Admin');
    const nav = screen.getByRole('navigation', { name: 'Ana gezinme' });
    expect(within(nav).getByRole('link', { name: 'Ders Panosu' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Yönetim Paneli' })).toHaveAttribute('href', '/yonetim');
  });

  it('K19_InstructorDoesNotSeeManagementLink', () => {
    signIn('Instructor');
    expect(screen.queryByRole('link', { name: 'Yönetim Paneli' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Ders Panosu' })).toBeInTheDocument();
  });

  it('R6_5_MobileMenuOpensWithNavigationAndLogout', async () => {
    const user = userEvent.setup();
    signIn('Admin');
    expect(screen.queryByTestId('mobile-menu')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));
    const menu = screen.getByTestId('mobile-menu');
    expect(within(menu).getByRole('link', { name: 'Ders Panosu' })).toBeInTheDocument();
    expect(within(menu).getByRole('link', { name: 'Yönetim Paneli' })).toBeInTheDocument();
    await user.click(within(menu).getByRole('button', { name: 'Çıkış' }));
    expect(authStore.getToken()).toBeNull();
  });
});
