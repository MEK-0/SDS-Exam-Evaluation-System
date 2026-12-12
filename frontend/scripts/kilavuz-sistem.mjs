// Sistem Yöneticisi ve ortak ekranlar (giriş, şifre değiştirme, tanıtım turu) için kılavuz görüntüleri.
import { USERS, api, loginApi } from './kilavuz-ortak.mjs';

export async function runSystemAdmin({ page, shot, step, open, login, disableTour }) {
  await step('ortak giriş', async () => {
    await page.context().clearCookies();
    await page.goto('/login');
    await page.getByRole('heading', { name: 'Giriş Yap' }).waitFor();
    await shot('ortak-01-giris', {
      highlight: [
        page.getByLabel('E-posta'),
        page.getByLabel('Şifre', { exact: true }),
        page.getByRole('button', { name: 'Giriş Yap' }),
      ],
    });
  });

  await step('ortak şifremi unuttum', async () => {
    await page.goto('/forgot-password');
    await shot('ortak-02-sifremi-unuttum');
  });

  await step('sistem giriş', () => login(USERS.sistem));

  await step('ortak şifre değiştirme', async () => {
    await open('/change-password');
    await shot('ortak-03-sifre-degistir');
  });

  await step('kullanıcılar', async () => {
    await open('/sistem/kullanicilar');
    await shot('sistem-01-kullanicilar', {
      highlight: [
        page.getByText('Yeni Hesap Aç').first(),
        page.getByText('Fakülte Dekanları').first(),
        page.getByText('Tüm Kullanıcılar').first(),
      ],
    });
  });

  await step('hesap açma formu', async () => {
    await open('/sistem/kullanicilar');
    await page.getByLabel('Ad', { exact: true }).fill('Örnek');
    await page.getByLabel('Soyad').fill('Kullanıcı');
    await page.getByLabel('E-posta (kullanıcı adı)').fill('ornek.kullanici@sds.local');
    await shot('sistem-02-hesap-acma', {
      highlight: [
        page.getByLabel('Rol'),
        page.getByLabel('Ad', { exact: true }),
        page.getByLabel('E-posta (kullanıcı adı)'),
        page.getByRole('button', { name: 'Hesap Aç' }),
      ],
    });
  });

  await step('şifre sıfırlama düğmesi', async () => {
    await open('/sistem/kullanicilar');
    await shot('sistem-03-sifre-sifirla', { highlight: [page.getByRole('button', { name: 'Şifre Sıfırla' })] });
  });

  await step('teknik ayarlar', async () => {
    await open('/sistem/ayarlar');
    await shot('sistem-04-teknik-ayarlar', { highlight: [page.getByText('API anahtarı tanımlı mı?'), page.getByRole('button', { name: 'Bağlantıyı Test Et' })] });
  });

  await step('yz bağlantı testi', async () => {
    await open('/sistem/ayarlar');
    await page.getByRole('button', { name: 'Bağlantıyı Test Et' }).click();
    await page.waitForTimeout(2500);
    await shot('sistem-05-baglanti-testi');
  });

  await step('sistem logları', async () => {
    await open('/sistem/loglar');
    await shot('sistem-06-loglar', {
      highlight: [page.getByRole('button', { name: 'PDF İndir' }), page.getByLabel('İşlem')],
    });
  });

  await step('tanıtım turu', async () => {
    const token = await loginApi(USERS.hoca);
    await api('/me/tour', token, { method: 'PUT', body: { tourDisabled: false, completedTours: [] } });
    await login(USERS.hoca);
    await open('/dashboard');
    await shot('ortak-04-tanitim-turu');
    await disableTour(USERS.hoca);
  });
}
