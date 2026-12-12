// Bölüm Başkanlığı rolü için kılavuz görüntüleri: Bologna, koordinatör hesapları, ders açma, ders atama, rapor inceleme.
import { rm, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { ROOT, COURSES, USERS, findCourse } from './kilavuz-ortak.mjs';
import { readFile } from 'node:fs/promises';

export async function runHead({ page, shot, step, open, login, closeDialog }) {
  await step('başkan giriş', () => login(USERS.baskan));

  await step('pano ve bekleyen rapor', async () => {
    await open('/dashboard');
    await shot('baskan-01-pano', {
      highlight: [page.getByText(/İnceleme bekleyen rapor/), page.getByRole('button', { name: 'Yeni Ders Ekle' }), page.getByRole('link', { name: 'Bölüm Değerlendirmesi' })],
    });
  });

  await step('bologna içe aktarma', async () => {
    await open('/yonetim/bologna');
    await shot('baskan-02-bologna', {
      highlight: [page.getByRole('button', { name: "Bologna'dan Getir" }), page.getByText('Dosya Yükle (.json, .xlsx)'), page.getByRole('button', { name: 'Excel Şablonunu İndir' })],
    });
  });

  await step('bologna dosya önizleme', async () => {
    const catalog = JSON.parse(await readFile(`${ROOT}test-data/bologna/bologna-demo-anonim.json`, 'utf8'));
    const course = catalog.courses.find(item => item.code === COURSES.ana);
    course.ects = (course.ects ?? 0) + 1;
    course.learningOutcomes[0].description += ' (güncellenmiş ifade)';
    const file = `${tmpdir()}/sds-bologna-kilavuz.json`;
    await writeFile(file, JSON.stringify(catalog));
    await open('/yonetim/bologna');
    const preview = page.waitForResponse(response => response.url().includes('/preview/file') && response.ok());
    await page.getByLabel('Bologna dosyası').setInputFiles(file);
    await preview;
    await shot('baskan-03-bologna-onizleme', { scroll: page.getByText(/fark|Değişiklik|güncellen/i), fullPage: false });
    await rm(file, { force: true });
  });

  await step('koordinatör hesapları', async () => {
    await open('/yonetim/bologna');
    await shot('baskan-04-koordinator-hesaplari', {
      scrollStart: page.getByText('2. Koordinatör hesapları'),
      highlight: [page.getByText(/koordinatörün hesabı yok/), page.getByRole('checkbox').first()],
    });
  });

  await step('dönemin derslerini açma', async () => {
    await open('/yonetim/bologna');
    await shot('baskan-05-donem-dersleri', {
      scrollStart: page.getByText('3. Dönemin derslerini aç'),
      highlight: [page.getByRole('button', { name: 'Dönemin Derslerini Aç' })],
    });
  });

  await step('ders ekleme', async () => {
    await open('/dashboard');
    await page.getByRole('button', { name: 'Yeni Ders Ekle' }).click();
    await page.waitForTimeout(800);
    await shot('baskan-06-yeni-ders', {
      highlight: [page.getByLabel('Katalog Dersi'), page.getByLabel('Dönem'), page.getByLabel('Sorumlu Öğretim Elemanı'), page.getByRole('button', { name: 'Dersi Oluştur' })],
    });
    await closeDialog();
  });

  await step('ders ve öğretim elemanı eşleştirme', async () => {
    const course = await findCourse(COURSES.ana);
    await open(`/course/${course.id}`);
    await shot('baskan-07-ders-hoca-eslestirme', {
      scroll: page.getByText('Yardımcılar').first(),
      highlight: [page.getByText('Yardımcılar').first()],
    });
  });

  await step('bölüm değerlendirmesi', async () => {
    await open('/bolum-degerlendirmesi');
    await shot('baskan-08-bolum-degerlendirmesi', {
      highlight: [page.getByRole('button', { name: 'Kabul Et' }), page.getByRole('button', { name: /Revizyon/i }), page.getByLabel('Rapor durumu')],
    });
  });

  await step('revizyon iste', async () => {
    await open('/bolum-degerlendirmesi');
    await page.getByRole('button', { name: /Revizyon/i }).click();
    await page.waitForTimeout(800);
    const note = page.getByRole('textbox').last();
    await note.fill('Dönem değerlendirme metnine öğrenme çıktısı başarı yorumunu ekleyiniz.');
    await shot('baskan-09-revizyon-iste');
    await closeDialog();
  });

  await step('raporlar ve loglar', async () => {
    await open('/yonetim');
    await page.getByRole('tab', { name: 'Denetim Kaydı' }).click();
    await page.waitForLoadState('networkidle');
    await shot('baskan-10-denetim-kaydi', { highlight: [page.getByRole('button', { name: 'PDF İndir' })] });
  });
}
