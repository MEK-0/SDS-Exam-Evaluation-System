// Yardımcı Öğretim Elemanı rolü için kılavuz görüntüleri: yetkisi dar çalışma alanı ve yalnız kendi işlem kayıtları.
import { COURSES, USERS, findCourse } from './kilavuz-ortak.mjs';

export async function runAssistant({ page, shot, step, open, login }) {
  const main = await findCourse(COURSES.ana);

  await step('yardımcı giriş', () => login(USERS.yardimci));

  await step('pano', async () => {
    await open('/dashboard');
    await shot('yardimci-01-pano', {
      highlight: [page.getByText('BİLGİSAYAR MİMARİSİ VE ORGANİZASYONU').first(), page.getByRole('link', { name: 'İşlem Kayıtlarım' })],
    });
  });

  await step('ders sayfası', async () => {
    await open(`/course/${main.id}`);
    await shot('yardimci-02-ders-sayfasi', {
      highlight: [page.getByText('Bölüm başkanlığı raporu:'), page.getByText('Yardımcılar').first()],
    });
  });

  await step('işlem kayıtlarım', async () => {
    await open('/islem-kayitlari');
    await shot('yardimci-03-islem-kayitlarim', { highlight: [page.getByRole('button', { name: 'PDF İndir' })] });
  });
}
