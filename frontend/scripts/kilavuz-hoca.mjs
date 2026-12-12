// Öğretim Elemanı rolü için kılavuz görüntüleri: ders, plan, yardımcı, sınav sihirbazı, analiz, dönem değerlendirmesi, rapor gönderme.
import { COURSES, USERS, api, findCourse, loginApi } from './kilavuz-ortak.mjs';
import { runWizard } from './kilavuz-sihirbaz.mjs';

export async function runInstructor(tools) {
  const { page, shot, step, open, login } = tools;
  const main = await findCourse(COURSES.ana);
  const mainFinal = main.exams.find(item => item.examType === 'Final');

  await step('hoca giriş', () => login(USERS.hoca));
  if (process.env.KILAVUZ_SADECE_SIHIRBAZ === '1') return runWizard(tools);

  await step('pano', async () => {
    await open('/dashboard');
    await shot('hoca-01-pano', {
      highlight: [page.getByText('BİLGİSAYAR MİMARİSİ VE ORGANİZASYONU').first(), page.getByRole('link', { name: 'İşlem Kayıtlarım' })],
    });
  });

  await step('ders sayfası ve kilitli rapor', async () => {
    await open(`/course/${main.id}`);
    await shot('hoca-02-ders-sayfasi', {
      highlight: [page.getByText('Bölüm başkanlığı raporu:'), page.getByRole('button', { name: 'Geri Çek' }), page.getByText('Dönem Değerlendirme').first()],
    });
  });

  await step('rapor geri çekme', async () => {
    await open(`/course/${main.id}`);
    await page.getByRole('button', { name: 'Geri Çek' }).click();
    await page.waitForTimeout(800);
    const confirm = page.getByRole('button', { name: /Geri Çek|Onayla/ }).last();
    await confirm.click();
    await page.waitForTimeout(1500);
    await shot('hoca-03-geri-cekildi', { highlight: [page.getByText('Bölüm başkanlığı raporu:')] });
  });

  await step('yardımcı işlemi (kendi kimliğiyle kayıt)', async () => {
    const token = await loginApi(USERS.yardimci);
    const state = await api(`/exams/${mainFinal.id}/commentary`, token);
    await api(`/exams/${mainFinal.id}/commentary`, token, { method: 'PUT', body: { text: state.saved.text } });
  });

  await step('değerlendirme planı', async () => {
    await open(`/course/${main.id}`);
    await shot('hoca-04-degerlendirme-plani', {
      scroll: page.getByText('Değerlendirme Planı').first(),
      highlight: [page.getByText('Vize (%40)'), page.getByText('Final (%60)'), page.getByRole('button', { name: 'Planı Kaydet' })],
    });
  });

  await step('yardımcı atama', async () => {
    await open(`/course/${main.id}`);
    await shot('hoca-05-yardimci-atama', {
      scroll: page.getByText('Yardımcılar').first(),
      highlight: [page.getByText('Yardımcılar').first(), page.getByRole('button', { name: 'Yardımcıyı Kaldır' })],
    });
  });

  await step('diğer bileşenler', async () => {
    await open(`/course/${main.id}`);
    await shot('hoca-06-diger-bilesenler', {
      scroll: page.getByText('Diğer Bileşenler').first(),
      highlight: [page.getByText('Bütünleme').first(), page.getByText('Diğer Bileşenler').first()],
    });
  });

  await step('sınav analizi', async () => {
    await open(`/course/${main.id}/exam/Final/analysis/${mainFinal.id}`);
    await shot('hoca-23-sinav-analizi', {
      highlight: [page.getByRole('button', { name: 'Örnek Kâğıtlar' }), page.getByRole('button', { name: 'PDF İndir' })],
    });
  });

  await step('yz değerlendirmesi', async () => {
    await open(`/course/${main.id}/exam/Final/analysis/${mainFinal.id}`);
    await shot('hoca-24-yz-degerlendirme', {
      scrollStart: page.getByText('Değerlendirme ve İyileştirme Önerileri'),
      highlight: [page.getByText('Değerlendirme ve İyileştirme Önerileri'), page.getByRole('button', { name: 'Düzenle' }).first()],
    });
    await page.getByRole('button', { name: 'Düzenle' }).first().click();
    await page.waitForTimeout(600);
    await shot('hoca-25-yz-degerlendirme-duzenle', {
      scrollStart: page.getByText('Değerlendirme metni'),
      highlight: [page.getByRole('button', { name: 'Onayla ve Kaydet' })],
    });
  });

  await step('örnek kâğıtlar', async () => {
    await open(`/course/${main.id}/exam/Final/sample-papers/${mainFinal.id}`);
    await shot('hoca-26-ornek-kagitlar', {
      highlight: [page.getByText('Her gruptan öğrenci sayısı'), page.getByRole('button', { name: 'Optik Görünümlü PDF' })],
    });
  });

  await step('dönem değerlendirmesi', async () => {
    await open(`/course/${main.id}/term-analysis`);
    await shot('hoca-27-donem-degerlendirmesi', {
      highlight: [page.getByText('Vize %40 · Final %60'), page.getByRole('button', { name: 'Dönemleri Karşılaştır' })],
    });
  });

  await step('yz dönem değerlendirmesi', async () => {
    await open(`/course/${main.id}/term-analysis`);
    await shot('hoca-28-yz-donem-degerlendirmesi', {
      scrollStart: page.getByText('Dönem Değerlendirmesi ve İyileştirme Önerileri'),
      highlight: [page.getByText('Dönem Değerlendirmesi ve İyileştirme Önerileri')],
    });
  });

  await step('rapor gönderme', async () => {
    await open(`/course/${main.id}`);
    await shot('hoca-29-rapor-gonder', { highlight: [page.getByRole('button', { name: /Bölüm Başkanlığına Gönder/ })] });
    await page.getByRole('button', { name: /Bölüm Başkanlığına Gönder/ }).click();
    await page.waitForTimeout(800);
    const confirm = page.getByRole('button', { name: /Gönder/ }).last();
    await confirm.click();
    await page.waitForTimeout(1500);
    await shot('hoca-30-gonderildi', { highlight: [page.getByText('Bölüm başkanlığı raporu:')] });
  });

  await step('işlem kayıtlarım', async () => {
    await open('/islem-kayitlari');
    await shot('hoca-31-islem-kayitlarim', { highlight: [page.getByRole('button', { name: 'PDF İndir' })] });
  });
  if (process.env.KILAVUZ_SIHIRBAZ !== '0') await runWizard(tools);
}
