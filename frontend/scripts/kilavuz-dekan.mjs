// Dekanlık rolü için kılavuz görüntüleri: dönem, bölüm, not politikası, optik şablon, bölüm değerlendirmesi, raporlar, loglar.
import { USERS } from './kilavuz-ortak.mjs';

export async function runDean({ page, shot, step, open, login, closeDialog }) {
  await step('dekan giriş', () => login(USERS.dekan));

  const tab = async label => {
    await open('/yonetim');
    await page.getByRole('tab', { name: label }).click();
    await page.waitForLoadState('networkidle');
  };

  await step('yönetim paneli', async () => {
    await open('/yonetim');
    await shot('dekan-01-yonetim-paneli', {
      highlight: [page.getByRole('tab', { name: 'Bölümler ve Dönemler' }), page.getByRole('link', { name: 'Bölüm Değerlendirmesi' }), page.getByRole('link', { name: 'Kurum Raporları' })],
    });
  });

  await step('bölümler', async () => {
    await tab('Bölümler ve Dönemler');
    await shot('dekan-02-bolum-olusturma', {
      scroll: page.getByRole('button', { name: 'Bölüm Oluştur' }),
      highlight: [page.getByLabel('Yeni bölüm adı'), page.getByRole('button', { name: 'Bölüm Oluştur' })],
    });
  });

  await step('bölüm başkanı atama', async () => {
    await tab('Bölümler ve Dönemler');
    await shot('dekan-03-bolum-baskani-atama', {
      scroll: page.getByRole('button', { name: 'Başkan Ata' }).first(),
      highlight: [page.getByRole('button', { name: 'Başkan Ata' }).first(), page.getByRole('button', { name: 'Başkanlığı Kaldır' })],
    });
  });

  await step('dönem yönetimi', async () => {
    await tab('Bölümler ve Dönemler');
    await shot('dekan-04-donem-yonetimi', {
      scroll: page.getByText('Akademik Yıllar ve Dönemler'),
      highlight: [page.getByRole('button', { name: 'Kapalı Yap' }), page.getByRole('button', { name: 'Yıl Oluştur' }), page.getByRole('button', { name: 'Dönem Oluştur' })],
    });
  });

  await step('dönem kapatma', async () => {
    await tab('Bölümler ve Dönemler');
    await page.getByRole('button', { name: 'Kapalı Yap' }).click();
    await page.waitForTimeout(1200);
    await shot('dekan-05-donem-kapatma-onayi');
    await closeDialog();
    const cancel = page.getByRole('button', { name: /Vazgeç|İptal/ });
    if (await cancel.count()) await cancel.first().click();
  });

  await step('not politikası', async () => {
    await tab('Notlandırma Yönetmeliği');
    await shot('dekan-06-not-politikasi', {
      highlight: [page.getByText('Harf alt sınırları'), page.getByText('Sınav Ağırlıkları'), page.getByRole('button', { name: 'Kaydet' })],
    });
  });

  await step('optik şablonlar', async () => {
    await tab('Optik Form Ayarları');
    await shot('dekan-07-optik-sablonlar', {
      highlight: [page.getByText('Kayıtlı formlar:'), page.getByText('Canlı önizleme')],
    });
  });

  await step('bölüm değerlendirmesi', async () => {
    await open('/bolum-degerlendirmesi');
    await shot('dekan-08-bolum-degerlendirmesi', {
      highlight: [page.getByText(/Tümünü İndir/), page.getByLabel('Bölüm'), page.getByRole('button', { name: 'PDF İndir' }).first()],
    });
  });

  await step('fakülte raporları', async () => {
    await open('/raporlar');
    await shot('dekan-09-fakulte-raporlari', {
      highlight: [page.getByLabel('Rapor'), page.getByRole('button', { name: 'PDF İndir' }), page.getByRole('button', { name: 'Excel İndir' })],
    });
  });

  await step('denetim kaydı', async () => {
    await tab('Denetim Kaydı');
    await shot('dekan-10-denetim-kaydi', {
      highlight: [page.getByRole('button', { name: 'PDF İndir' }), page.getByLabel('İşlem')],
    });
  });
}
