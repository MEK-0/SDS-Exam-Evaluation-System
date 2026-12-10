/* Header gezinmesini, rol rozetini ve mobil menü davranışını doğrular. */
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, describe, expect, it } from 'vitest';
import { authStore } from '../../services/authStore';
import { dean, head, instructor, systemAdmin } from '../../test/authUsers';
import type { AuthUser } from '../../types/api';
import { AppLayout } from './AppLayout';

function signIn(user: AuthUser) {
  authStore.setSession('token', { ...user, displayName: 'Emre Toplu' });
  return render(
    <MemoryRouter>
      <AppLayout><p>İçerik</p></AppLayout>
    </MemoryRouter>,
  );
}

afterEach(() => authStore.clear());

describe('AppLayout', () => {
  it('R_FOTO_11_HeaderShowsRoleBadge', () => {
    signIn(dean({ roles: ['Dean', 'Instructor'] }));
    expect(screen.getByTestId('role-badge')).toHaveTextContent('Dekan + Öğretim Elemanı');
  });

  it('K19_ManagementUserSeesPanelLinks', () => {
    signIn(dean());
    const nav = screen.getByRole('navigation', { name: 'Ana gezinme' });
    expect(within(nav).getByRole('link', { name: 'Ders Panosu' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Yönetim Paneli' })).toHaveAttribute('href', '/yonetim');
  });

  it('K19_InstructorDoesNotSeeManagementLink', () => {
    signIn(instructor());
    expect(screen.queryByRole('link', { name: 'Yönetim Paneli' })).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Derslerim' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'İşlem Kayıtlarım' })).toHaveAttribute('href', '/islem-kayitlari');
  });

  it('ROL_SystemAdminSeesOnlySystemMenu', () => {
    signIn(systemAdmin());
    const nav = screen.getByRole('navigation', { name: 'Ana gezinme' });
    expect(within(nav).getByRole('link', { name: 'Kullanıcılar' })).toHaveAttribute('href', '/sistem/kullanicilar');
    expect(within(nav).getByRole('link', { name: 'Teknik Ayarlar' })).toBeInTheDocument();
    expect(within(nav).getByRole('link', { name: 'Sistem Logları' })).toBeInTheDocument();
    expect(within(nav).queryByRole('link', { name: 'Ders Panosu' })).not.toBeInTheDocument();
    expect(screen.getByTestId('role-badge')).toHaveTextContent('Sistem Yöneticisi');
  });

  it('IP9_DepartmentEvaluationLinkVisibleOnlyToDeanAndHead', () => {
    const first = signIn(dean());
    expect(screen.getByRole('link', { name: 'Bölüm Değerlendirmesi' })).toHaveAttribute('href', '/bolum-degerlendirmesi');
    first.unmount();
    authStore.clear();
    const second = signIn(head());
    expect(screen.getByRole('link', { name: 'Bölüm Değerlendirmesi' })).toBeInTheDocument();
    second.unmount();
    authStore.clear();
    signIn(instructor());
    expect(screen.queryByRole('link', { name: 'Bölüm Değerlendirmesi' })).not.toBeInTheDocument();
  });

  it('Y5_36_HeaderLinksToQuestionBank', () => {
    signIn(instructor());
    expect(screen.getByRole('link', { name: 'Soru Bankası' })).toHaveAttribute('href', '/soru-bankasi');
  });

  it('R6_5_MobileMenuOpensWithNavigationAndLogout', async () => {
    const user = userEvent.setup();
    signIn(dean());
    expect(screen.queryByTestId('mobile-menu')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Menüyü aç' }));
    const menu = screen.getByTestId('mobile-menu');
    expect(within(menu).getByRole('link', { name: 'Ders Panosu' })).toBeInTheDocument();
    expect(within(menu).getByRole('link', { name: 'Yönetim Paneli' })).toBeInTheDocument();
    await user.click(within(menu).getByRole('button', { name: 'Çıkış' }));
    expect(authStore.getToken()).toBeNull();
  });
});
