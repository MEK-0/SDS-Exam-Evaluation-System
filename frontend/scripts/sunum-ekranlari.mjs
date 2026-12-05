// Demo yığınında sunum ekran turunu çalıştırır; bulunamayan adımı atlayıp sonunda listeler.
import { mkdir, readdir, readFile, rename, rm, stat, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));
const OUTPUT = `${ROOT}docs/sunum-ekranlari`;
const DOWNLOADS = `${OUTPUT}/indirilenler`;
const PRIMARY = '3301752';
const SECOND = '3301551';
const withVideo = process.argv.includes('--video');

const vars = Object.fromEntries(
  (await readFile(`${ROOT}.demo/vars`, 'utf8'))
    .split('\n')
    .filter(line => line.includes('='))
    .map(line => [line.slice(0, line.indexOf('=')), line.slice(line.indexOf('=') + 1)]),
);
const BASE = process.env.SDS_DEMO_URL ?? `http://127.0.0.1:${vars.SDS_WEB_PORT}`;
const PASSWORD = vars.SDS_DEMO_PASSWORD;
const ADMIN = vars.Bootstrap__AdminUsername;

const catalogPath = `${ROOT}test-data/bologna/bologna-bilgisayar-muhendisligi.json`;
const catalog = JSON.parse(await readFile(catalogPath, 'utf8'));
const PERSONA = catalog.courses.find(course => course.code === PRIMARY).coordinatorUsername;

async function api(path, token, body) {
  const response = await fetch(`${BASE}/api${path}`, {
    method: body ? 'POST' : 'GET',
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  if (!response.ok) throw new Error(`${path} -> ${response.status}`);
  return (await response.json()).data;
}

async function findTargets() {
  const { accessToken } = await api('/auth/login', null, { username: ADMIN, password: PASSWORD });
  const courses = await api('/courses', accessToken);
  const current = code => courses.find(course => course.code === code && course.academicYear === '2026-2027');
  const course = current(PRIMARY);
  const other = current(SECOND);
  const exams = course ? await api(`/courses/${course.id}/exams`, accessToken) : [];
  return { course, other, exam: exams.find(item => item.examType === 'Final') ?? exams[0] };
}

await rm(OUTPUT, { recursive: true, force: true });
await mkdir(DOWNLOADS, { recursive: true });

const browser = await chromium.launch();
const viewport = { width: 1440, height: 900 };
const context = await browser.newContext({
  viewport,
  locale: 'tr-TR',
  acceptDownloads: true,
  ...(withVideo ? { recordVideo: { dir: OUTPUT, size: viewport } } : {}),
});
context.setDefaultTimeout(15000);
const page = await context.newPage();

const skipped = [];
let sequence = 0;
let targets = {};
try {
  targets = await findTargets();
} catch (error) {
  skipped.push(`hedef kayıtlar: ${error.message}`);
}

async function settle() {
  await page.waitForLoadState('networkidle');
  await page.getByText(/(yükleniyor|kontrol ediliyor)\.\.\./i).first().waitFor({ state: 'hidden' });
  await page.waitForTimeout(600);
}

async function shot(name) {
  await settle();
  sequence += 1;
  await page.screenshot({ path: `${OUTPUT}/${String(sequence).padStart(2, '0')}-${name}.png`, fullPage: true });
}

async function step(name, action) {
  try {
    await action();
  } catch (error) {
    skipped.push(`${name}: ${error.message.split('\n')[0]}`);
  }
}

async function open(path, heading) {
  await page.evaluate(target => {
    window.history.pushState({}, '', target);
    window.dispatchEvent(new PopStateEvent('popstate'));
  }, path);
  await settle();
  if (new URL(page.url()).pathname === '/login' && path !== '/login') throw new Error('Oturum açık değil.');
  if (heading) await page.getByRole('heading', { name: heading }).first().waitFor();
}

async function login(username) {
  await page.goto(`${BASE}/login`);
  await page.getByLabel('E-posta').fill(username);
  await page.getByLabel('Şifre', { exact: true }).fill(PASSWORD);
  await page.getByRole('button', { name: 'Giriş Yap' }).click();
  await page.waitForURL(url => !url.pathname.startsWith('/login'));
}

await step('giriş', async () => {
  await page.goto(`${BASE}/login`);
  await page.getByRole('heading', { name: 'Giriş Yap' }).waitFor();
  await shot('giris');
});

await step('yönetici girişi', () => login(ADMIN));

const tabs = [
  ['yonetim-sifre', 'Şifre Sıfırlama'],
  ['yonetim-kullanici', 'Kullanıcı İşlemleri'],
  ['yonetim-notlandirma', 'Notlandırma Yönetmeliği'],
  ['yonetim-optik', 'Optik Form Ayarları'],
  ['yonetim-bolum-donem', 'Bölümler ve Dönemler'],
];
for (const [name, label] of tabs) {
  await step(label, async () => {
    await open('/yonetim', 'Yönetim Paneli');
    await page.getByRole('tab', { name: label }).click();
    await shot(name);
  });
}

await step('optik canlı önizleme', async () => {
  await open('/yonetim?sekme=optik', 'Yönetim Paneli');
  await page.getByRole('button', { name: /Demo optik formu/ }).click();
  await page.getByLabel('Optik okuyucudan bir satır yapıştır').fill('900000001ABEACDBEACDBEACDBEACDBEACD');
  await shot('optik-canli-onizleme');
});

await step('denetim kaydı', async () => {
  await open('/yonetim', 'Yönetim Paneli');
  await page.getByRole('tab', { name: 'Denetim Kaydı' }).click();
  await shot('denetim-kaydi');
});

await step('Bologna fark önizleme', async () => {
  const changed = structuredClone(catalog);
  const course = changed.courses.find(item => item.code === PRIMARY);
  course.ects = (course.ects ?? 0) + 1;
  course.learningOutcomes[0].description += ' (güncellenmiş ifade)';
  const file = `${tmpdir()}/sds-bologna-fark.json`;
  await writeFile(file, JSON.stringify(changed));
  await open('/yonetim/bologna', 'Bologna İçe Aktarma');
  await page.getByLabel('Bölüm').selectOption({ label: 'Bilgisayar Mühendisliği' });
  const preview = page.waitForResponse(response => response.url().includes('/preview/file') && response.ok());
  await page.getByLabel('Bologna dosyası').setInputFiles(file);
  await preview;
  await shot('bologna-fark-onizleme');
  await rm(file, { force: true });
});

await step('kurum raporları', async () => {
  await open('/raporlar');
  await shot('kurum-raporlari');
});

await step('koordinatör girişi', () => login(PERSONA));

await step('koordinatör panosu', async () => {
  await open('/dashboard');
  await shot('koordinator-panosu');
});

await step('erişim reddi', async () => {
  await open(`/course/${targets.other.id}`);
  await page.getByText('Ders yüklenemedi').waitFor();
  await shot('erisim-reddi');
});

await step('ders sayfası', async () => {
  await open(`/course/${targets.course.id}`, targets.course.name);
  await shot('ders-sayfasi');
});

const wizard = [
  ['sihirbaz-1-dosya', 'new'],
  ['sihirbaz-2-cevap-anahtari', 'answer-key'],
  ['sihirbaz-3-eslestirme', 'matching'],
  ['sihirbaz-4-not-duzenleme', 'grades'],
  ['sihirbaz-5-ogrenme-ciktilari', 'learning-outcomes'],
];
for (const [name, path] of wizard) {
  await step(name, async () => {
    const { course, exam } = targets;
    await open(`/course/${course.id}/exam/${exam.examType}/${path}?examId=${exam.id}`);
    if (!page.url().includes(`/${path}?`)) throw new Error('Adım başka sayfaya yönlendirdi.');
    await shot(name);
  });
}

await step('analiz', async () => {
  const { course, exam } = targets;
  await open(`/course/${course.id}/exam/${exam.examType}/analysis/${exam.id}`, 'Sınav Başarı Analiz Raporu');
  await shot('sinav-analizi');
});

for (const label of ['PDF İndir', 'Excel İndir', 'Word İndir']) {
  await step(`rapor indirme (${label})`, async () => {
    const download = page.waitForEvent('download', { timeout: 120000 });
    download.catch(() => {});
    await page.getByRole('button', { name: label }).first().click();
    const file = await download;
    const path = `${DOWNLOADS}/${file.suggestedFilename()}`;
    await file.saveAs(path);
    if ((await stat(path)).size === 0) throw new Error('İndirilen dosya boş.');
  });
}

await step('rapor indirme ekranı', () => shot('rapor-indirme'));

const coursePages = [
  ['donem-degerlendirme', 'term-analysis', 'Dönem Analiz Raporu'],
  ['donem-karsilastirma', 'term-comparison', 'Dönem Karşılaştırması'],
  ['mudek-ders-dosyasi', 'course-file', 'Ders Değerlendirme Dosyası'],
];
for (const [name, path, heading] of coursePages) {
  await step(name, async () => {
    await open(`/course/${targets.course.id}/${path}`, heading);
    await shot(name);
  });
}

await step('soru bankası', async () => {
  await open('/soru-bankasi', 'Soru Bankası');
  await shot('soru-bankasi');
});

const video = page.video();
await context.close();
if (video) await rename(await video.path(), `${OUTPUT}/tur.webm`);
await browser.close();

console.log('\nOluşan dosyalar:');
for (const folder of [OUTPUT, DOWNLOADS]) {
  for (const entry of (await readdir(folder, { withFileTypes: true })).filter(item => item.isFile())) {
    const { size } = await stat(`${folder}/${entry.name}`);
    console.log(`  ${folder.slice(ROOT.length)}/${entry.name}  ${size} bayt`);
  }
}
console.log(skipped.length ? `\nAtlanan adımlar:\n  ${skipped.join('\n  ')}` : '\nAtlanan adım yok.');
