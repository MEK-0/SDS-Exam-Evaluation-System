// Öğretim elemanı kılavuzu: Final sınavını baştan sona (5 adım) çalıştırıp her adımdan görüntü alır.
import { ROOT, COURSES, USERS, api, findCourse, loginApi } from './kilavuz-ortak.mjs';

const FILES = `${ROOT}test-data/synthetic-exam-25/`;
const debug = process.env.KILAVUZ_DEBUG === '1';

async function buttons(page, label) {
  if (!debug) return;
  console.log(`  [${label}]`, (await page.getByRole('button').allTextContents()).map(item => item.trim()).filter(Boolean).join(' | '));
  console.log(`  [${label}] url`, page.url());
}

export async function runWizard({ page, shot, step, open, closeDialog }) {
  const course = await findCourse(COURSES.ucuncu);
  const existing = course.exams.find(item => item.examType === 'Final');
  const base = `/course/${course.id}/exam/Final`;
  let examId = existing?.id;
  const at = path => open(`${base}/${path}?examId=${examId}`);

  if (existing) {
    await step('sihirbaz devam', async () => {
      await at('new');
      await buttons(page, 'devam');
    });
  } else await step('sınav oluşturma menüsü', async () => {
    await open(`/course/${course.id}`);
    await page.getByRole('button', { name: 'Sınav işlemleri' }).nth(1).click();
    await shot('hoca-07-sinav-islemleri-menu', { highlight: [page.getByText('Yeni Sınav Girişi')] });
    await page.getByText('Yeni Sınav Girişi').click();
    await page.waitForTimeout(500);
    await shot('hoca-08-sinav-turu', {
      highlight: [page.getByRole('button', { name: 'Çoktan Seçmeli' }), page.getByRole('button', { name: 'Açık Uçlu' }), page.getByRole('button', { name: 'Karma' })],
    });
    await page.getByRole('button', { name: 'Çoktan Seçmeli' }).click();
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(600);
  });

  if (!existing) await step('adım 1 dosyalar', async () => {
    const template = page.getByLabel('Optik Form Şablonu');
    const options = await template.locator('option').allTextContents();
    const demo = options.find(item => item.includes('Demo optik'));
    await template.selectOption({ label: demo });
    const inputs = page.locator('input[type=file]');
    await inputs.nth(0).setInputFiles(`${FILES}Optik_Sinav_25.txt`);
    await inputs.nth(1).setInputFiles([`${FILES}Ogrenci_Listesi_1.xlsx`, `${FILES}Ogrenci_Listesi_2.xlsx`]);
    await page.waitForTimeout(600);
    await shot('hoca-09-sihirbaz-1-dosyalar', {
      highlight: [page.getByText('Optik Okuyucu Dosyası (.txt)'), page.getByText('Sınıf Listesi (.xlsx)'), page.getByLabel('Optik Form Şablonu'), page.getByRole('button', { name: 'Boş Optik Form İndir' })],
    });
    await buttons(page, 'adım1');
  });

  if (!existing) await step('adım 1 sınav kâğıdı', async () => {
    await shot('hoca-10-sinav-kagidi-alani', {
      scrollStart: page.getByText('Sınav Kağıdı (isteğe bağlı)'),
      highlight: [page.getByRole('button', { name: 'Sınav Kağıdı Yükle' })],
    });
  });

  if (!existing) await step('adım 1 yükleme', async () => {
    await page.getByRole('button', { name: 'Dosyaları Yükle' }).click();
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(1500);
    await buttons(page, 'adım1-sonrası');
  });

  examId ??= (await findCourse(COURSES.ucuncu)).exams.find(item => item.examType === 'Final')?.id;

  await step('adım 2 cevap anahtarı', async () => {
    await at('answer-key');
    await shot('hoca-11-sihirbaz-2-cevap-anahtari', {
      highlight: [page.getByLabel('Maksimum Puan'), page.getByRole('button', { name: 'Soruları Oluştur / Güncelle' }), page.getByText('Optikten seç').first(), page.getByRole('button', { name: 'Sınav kağıdından doldur' }).first()],
    });
    const selects = page.locator('select').filter({ hasText: 'Satır seçin' });
    for (let index = 0; index < 2; index++) {
      const select = selects.nth(index);
      const labels = await select.locator('option').allTextContents();
      const key = labels.find(item => /Cevap Anahtarı|ANSWER_KEY/i.test(item) && item.includes(index === 0 ? 'A' : 'B'));
      if (!key) throw new Error(`Cevap anahtarı satırı bulunamadı: ${labels.slice(0, 4).join(' / ')}`);
      await select.selectOption({ label: key });
      await page.waitForTimeout(400);
    }
    await shot('hoca-12-cevap-anahtari-dolu', {
      scroll: page.getByText('Sorular (25)').first(),
      highlight: [page.getByRole('button', { name: 'Kaydet' })],
    });
    await page.getByRole('button', { name: 'Kaydet' }).click();
    await page.waitForTimeout(1500);
    await buttons(page, 'adım2-kayıt');
  });

  await step('adım 3 eşleştirme', async () => {
    await at('matching');
    await shot('hoca-13-sihirbaz-3-eslestirme', {
      highlight: [page.getByText('Önerilen eşleşme'), page.getByText('Girmedi önerisi'), page.getByRole('button', { name: 'İleri' })],
    });
    await page.getByRole('button', { name: 'İleri' }).click();
    await page.waitForURL(/\/grades/);
  });

  await step('adım 4 not düzenleme', async () => {
    await at('grades');
    await shot('hoca-14-sihirbaz-4-not-duzenleme', {
      highlight: [page.getByRole('button', { name: 'Proje Notları Yükle' }), page.getByRole('button', { name: 'Bonus Ekle' }), page.getByText('Nihai Not').first()],
    });
  });

  await step('adım 4 proje notu', async () => {
    await at('grades');
    await page.getByRole('button', { name: 'Proje Notları Yükle' }).click();
    await page.waitForTimeout(600);
    await shot('hoca-15-proje-notu-ice-aktar');
    await closeDialog();
  });

  await step('adım 4 bonus', async () => {
    await at('grades');
    await page.locator('tbody input[type=checkbox]').first().check();
    await page.getByRole('button', { name: 'Bonus Ekle' }).click();
    await page.waitForTimeout(700);
    await shot('hoca-16-bonus-gerekce');
    await closeDialog();
    await buttons(page, 'bonus-kapat');
  });

  await step('adım 4 not düzeltme', async () => {
    await at('grades');
    const input = page.locator('tbody tr').nth(5).locator('input:not([type=checkbox])').last();
    await input.fill('30');
    await input.blur();
    await page.waitForTimeout(700);
    await shot('hoca-17-not-gerekce');
    await closeDialog();
  });

  await step('adım 5 öğrenme çıktıları', async () => {
    await at('learning-outcomes');
    await shot('hoca-18-sihirbaz-5-ogrenme-ciktilari', {
      highlight: [page.getByRole('button', { name: 'Eşlemeyi Öner' }), page.getByText('Kitapçık Soru Eşleştirme')],
    });
    await shot('hoca-19-ogrenme-cikti-eslestirme', {
      scroll: page.getByRole('button', { name: 'Yapay Zekâ ile Öner' }),
      highlight: [page.getByRole('button', { name: 'Yapay Zekâ ile Öner' }), page.getByRole('button', { name: 'Öğrenme Çıktılarını Getir' }), page.getByRole('button', { name: 'Kaydet ve Analizi Gör' })],
    });
  });

  await step('adım 5 tamamlama', async () => {
    const token = await loginApi(USERS.hoca);
    const fresh = await findCourse(COURSES.ucuncu);
    const exam = fresh.exams.find(item => item.examType === 'Final');
    const page5 = await api(`/exams/${exam.id}/learning-outcomes`, token);
    const numbers = Array.from({ length: 25 }, (_, index) => index + 1);
    const mappings = page5.outcomes.map((outcome, index) => ({
      learningOutcomeId: outcome.id,
      questionNumbers: numbers.filter(number => (number - 1) % page5.outcomes.length === index),
      shares: [],
    }));
    await api(`/exams/${exam.id}/complete`, token, {
      body: {
        bookletMappings: {
          mappings: [{
            referenceBookletCode: 'A',
            bookletCode: 'B',
            items: numbers.map(number => ({ referenceQuestionNumber: number, bookletQuestionNumber: number })),
          }],
        },
        learningOutcomeMappings: { mappings },
      },
    });
    await open(`${base}/analysis/${exam.id}`);
    await shot('hoca-20-sinav-tamamlandi');
  });

  await step('açık uçlu sınav', async () => {
    await open(`/course/${course.id}`);
    await page.getByRole('button', { name: 'Sınav işlemleri' }).nth(6).click();
    await page.getByText('Yeni Sınav Girişi').click();
    await page.getByRole('button', { name: 'Açık Uçlu' }).click();
    await page.waitForLoadState('networkidle');
    await page.waitForTimeout(800);
    await buttons(page, 'açık-uçlu');
    await shot('hoca-21-acik-uclu-sinav');
    const inputs = page.locator('input[type=file]');
    await inputs.first().setInputFiles([`${FILES}Ogrenci_Listesi_1.xlsx`]);
    await page.waitForTimeout(800);
    await page.getByRole('button', { name: 'Dosyaları Kaydet' }).click();
    await page.waitForTimeout(1500);
    await page.getByRole('button', { name: 'İleri' }).click();
    await page.waitForTimeout(1500);
    await buttons(page, 'açık-uçlu-2');
    await page.getByRole('button', { name: 'Kaydet ve İleri' }).click();
    await page.waitForTimeout(2000);
    await buttons(page, 'açık-uçlu-3');
    await shot('hoca-22-acik-uclu-not-girisi', {
      highlight: [page.getByRole('button', { name: 'Excel Şablonu İndir' }), page.getByRole('button', { name: "Excel'den Yükle" }), page.getByText('Girmedi işaretle').first()],
    });
    console.log((await page.evaluate(() => document.querySelector('main')?.innerText ?? '')).replace(/\n+/g, ' | ').slice(0, 900));
  });
}
