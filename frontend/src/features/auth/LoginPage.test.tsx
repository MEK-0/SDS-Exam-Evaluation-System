/* Girişten sonra rolün yönlendirmesini (R5-3) doğrular. */
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import { MemoryRouter, Route, Routes } from 'react-router-dom';
import { describe, expect, it, vi } from 'vitest';
import * as authApi from '../../services/authApi';
import { LoginPage } from './LoginPage';

vi.mock('../../services/authApi', () => ({ login: vi.fn() }));

async function loginAs(role: string) {
  vi.mocked(authApi.login).mockResolvedValue({ accessToken: 't', expiresAt: '', mustChangePassword: false, user: { id: 'u', username: 'a@b.c', displayName: 'Test', role, mustChangePassword: false } });
  render(<MemoryRouter initialEntries={['/login']}><Routes><Route path="/login" element={<LoginPage />} /><Route path="/yonetim" element={<p>YONETIM</p>} /><Route path="/dashboard" element={<p>PANO</p>} /></Routes></MemoryRouter>);
  fireEvent.change(screen.getByPlaceholderText('E-posta adresinizi giriniz'), { target: { value: 'a@b.c' } });
  fireEvent.change(screen.getByPlaceholderText('Şifrenizi giriniz'), { target: { value: 'x' } });
  fireEvent.click(screen.getByRole('button', { name: 'Giriş Yap' }));
}

describe('LoginPage redirect', () => {
  it('KK0_R5_3_AdminRedirectedToManagementPanel', async () => {
    await loginAs('Admin');
    await waitFor(() => expect(screen.getByText('YONETIM')).toBeInTheDocument());
  });

  it('KK0_R5_3_InstructorGoesToDashboard', async () => {
    await loginAs('Instructor');
    await waitFor(() => expect(screen.getByText('PANO')).toBeInTheDocument());
  });
});
