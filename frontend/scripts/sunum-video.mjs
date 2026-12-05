// Demo yığınında sunum için yavaş, görünür imleçli tek bir tur videosu kaydeder.
import { spawnSync } from 'node:child_process';
import { mkdir, mkdtemp, readFile, rm, stat, writeFile } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));
const OUTPUT = `${ROOT}docs/sunum-ekranlari`;
const WEBM = `${OUTPUT}/tur-yavas.webm`;
const MP4 = `${OUTPUT}/tur-yavas.mp4`;
const PRIMARY = '3301752';
const SECOND = '3301551';

const vars = Object.fromEntries(
  (await readFile(`${ROOT}.demo/vars`, 'utf8'))
    .split('\n')
    .filter(line => line.includes('='))
    .map(line => [line.slice(0, line.indexOf('=')), line.slice(line.indexOf('=') + 1)]),
);
const BASE = process.env.SDS_DEMO_URL ?? `http://127.0.0.1:${vars.SDS_WEB_PORT}`;
const PASSWORD = vars.SDS_DEMO_PASSWORD;
const ADMIN = vars.Bootstrap__AdminUsername;

const catalog = JSON.parse(await readFile(`${ROOT}test-data/bologna/bologna-bilgisayar-muhendisligi.json`, 'utf8'));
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
  const exams = await api(`/courses/${course.id}/exams`, accessToken);
  return { course, other: current(SECOND), exam: exams.find(item => item.examType === 'Final') ?? exams[0] };
}

function installCursor() {
  const attach = () => {
    const dot = document.createElement('div');
    dot.style.cssText = 'position:fixed;left:-50px;top:-50px;width:24px;height:24px;margin:-12px 0 0 -12px;'
      + 'border-radius:50%;background:rgba(220,38,38,.4);border:2px solid rgba(220,38,38,.85);'
      + 'pointer-events:none;z-index:2147483647;';
    document.documentElement.appendChild(dot);
    document.addEventListener('mousemove', event => {
      dot.style.left = `${event.clientX}px`;
      dot.style.top = `${event.clientY}px`;
    }, true);
    document.addEventListener('mousedown', event => {
      const ring = document.createElement('div');
      ring.style.cssText = `position:fixed;left:${event.clientX}px;top:${event.clientY}px;width:24px;height:24px;`
        + 'margin:-12px 0 0 -12px;border-radius:50%;border:3px solid rgba(220,38,38,.9);'
        + 'pointer-events:none;z-index:2147483647;';
      document.documentElement.appendChild(ring);
      ring.animate([{ transform: 'scale(1)', opacity: 1 }, { transform: 'scale(2.6)', opacity: 0 }], { duration: 500 })
        .onfinish = () => ring.remove();
    }, true);
  };
  if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', attach);
  else attach();
}

const targets = await findTargets();
await mkdir(OUTPUT, { recursive: true });
const scratch = await mkdtemp(`${tmpdir()}/sds-video-`);

const browser = await chromium.launch({ slowMo: 200 });
const viewport = { width: 1440, height: 900 };
const context = await browser.newContext({
  viewport,
  locale: 'tr-TR',
  acceptDownloads: true,
  recordVideo: { dir: scratch, size: viewport },
});
context.setDefaultTimeout(15000);
await context.addInitScript(installCursor);
const page = await context.newPage();
const startedAt = Date.now();
const skipped = [];

const wait = milliseconds => page.waitForTimeout(milliseconds);

async function settle() {
  await page.waitForLoadState('networkidle');
  await page.getByText(/(yükleniyor|kontrol ediliyor)\.\.\./i).first().waitFor({ state: 'hidden' });
}

async function opened(heading) {
  await settle();
  if (heading) await page.getByRole('heading', { name: heading }).first().waitFor();
  await wait(2500);
}

async function scrollTour() {
  const overflow = await page.evaluate(() => document.documentElement.scrollHeight - window.innerHeight);
  if (overflow <= 40) return;
  for (let moved = 0; moved < overflow; moved += 300) {
    await page.evaluate(() => window.scrollBy({ top: 300, behavior: 'smooth' }));
    await wait(450);
  }
  await wait(1500);
  await page.evaluate(() => window.scrollTo({ top: 0, behavior: 'smooth' }));
  await page.waitForFunction(() => window.scrollY === 0);
}

async function show(hold = 0) {
  if (hold) await wait(hold);
  await scrollTour();
}

async function point(target) {
  await target.waitFor();
  const offScreen = await target.evaluate(element => {
    const { top, bottom } = element.getBoundingClientRect();
    if (top >= 0 && bottom <= window.innerHeight) return false;
    element.scrollIntoView({ behavior: 'smooth', block: 'nearest' });
    return true;
  });
  if (offScreen) await wait(400);
  const box = await target.boundingBox();
  if (!box) throw new Error('Hedef görünür değil.');
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2, { steps: 20 });
  await wait(400);
}

async function click(target) {
  await point(target);
  await target.click();
}

async function go(path) {
  await page.evaluate(next => {
    window.history.pushState({}, '', next);
    window.dispatchEvent(new PopStateEvent('popstate'));
    window.scrollTo(0, 0);
  }, path);
}

async function clickOrGo(target, path) {
  try {
    await target.waitFor({ timeout: 3000 });
    await click(target);
  } catch {
    await go(path);
  }
  await page.waitForURL(url => `${url.pathname}${url.search}`.startsWith(path), { timeout: 5000 })
    .catch(() => go(path));
}

const navLink = name => page.getByRole('navigation', { name: 'Ana gezinme' }).getByRole('link', { name });

async function step(name, action) {
  try {
    await action();
  } catch (error) {
    skipped.push(`${name}: ${error.message.split('\n')[0]}`);
  }
}

async function typeSlowly(selector, text) {
  await click(page.locator(selector));
  await page.type(selector, text, { delay: 60 });
}

async function login(username) {
  await opened('Giriş Yap');
  await typeSlowly('input[type="email"]', username);
  await typeSlowly('input[autocomplete="current-password"]', PASSWORD);
  await click(page.getByRole('button', { name: 'Giriş Yap' }));
  await page.waitForURL(url => !url.pathname.startsWith('/login'));
}

await step('yönetici girişi', async () => {
  await page.goto(`${BASE}/login`);
  await login(ADMIN);
});

await step('yönetim paneli', async () => {
  await clickOrGo(navLink('Yönetim Paneli'), '/yonetim');
  await opened('Yönetim Paneli');
});

const tabs = ['Şifre Sıfırlama', 'Kullanıcı İşlemleri', 'Notlandırma Yönetmeliği', 'Optik Form Ayarları', 'Bölümler ve Dönemler'];
for (const label of tabs) {
  await step(label, async () => {
    await click(page.getByRole('tab', { name: label }));
    await opened();
    await show();
  });
}

await step('optik canlı önizleme', async () => {
  await click(page.getByRole('tab', { name: 'Optik Form Ayarları' }));
  await settle();
  await click(page.getByRole('button', { name: /Demo optik formu/ }));
  const line = page.getByLabel('Optik okuyucudan bir satır yapıştır');
  await click(line);
  await line.pressSequentially('900000001ABEACDBEACDBEACDBEACDBEACD', { delay: 60 });
  await opened();
  await show();
});

await step('denetim kaydı', async () => {
  await click(page.getByRole('tab', { name: 'Denetim Kaydı' }));
  await opened();
  await show(4000);
});

await step('Bologna fark önizleme', async () => {
  const changed = structuredClone(catalog);
  const course = changed.courses.find(item => item.code === PRIMARY);
  course.ects = (course.ects ?? 0) + 1;
  course.learningOutcomes[0].description += ' (güncellenmiş ifade)';
  const file = `${scratch}/sds-bologna-fark.json`;
  await writeFile(file, JSON.stringify(changed));
  await clickOrGo(page.getByRole('link', { name: 'Bologna İçe Aktarma' }), '/yonetim/bologna');
  await opened('Bologna İçe Aktarma');
  await page.getByLabel('Bölüm').selectOption({ label: 'Bilgisayar Mühendisliği' });
  await settle();
  const chooser = page.waitForEvent('filechooser');
  chooser.catch(() => {});
  await click(page.getByRole('button', { name: /Dosya Yükle/ }));
  const preview = page.waitForResponse(response => response.url().includes('/preview/file') && response.ok());
  preview.catch(() => {});
  await (await chooser).setFiles(file);
  await preview;
  await settle();
  await show(4000);
});

await step('koordinatör girişi', async () => {
  await page.evaluate(() => window.scrollTo(0, 0));
  await click(page.getByRole('button', { name: 'Oturumu kapat' }));
  await login(PERSONA);
});

await step('koordinatör panosu', async () => {
  await clickOrGo(navLink('Ders Panosu'), '/dashboard');
  await opened();
  await show();
});

await step('erişim reddi', async () => {
  await go(`/course/${targets.other.id}`);
  await page.getByText('Ders yüklenemedi').waitFor();
  await opened();
});

const coursePath = `/course/${targets.course.id}`;

await step('ders sayfası', async () => {
  await clickOrGo(navLink('Ders Panosu'), '/dashboard');
  await settle();
  await clickOrGo(page.locator(`a[href="${coursePath}"]`), coursePath);
  await opened(targets.course.name);
  await show();
});

const wizard = [
  ['sihirbaz 1', 'new'],
  ['sihirbaz 2', 'answer-key'],
  ['sihirbaz 3', 'matching'],
  ['sihirbaz 4', 'grades'],
  ['sihirbaz 5', 'learning-outcomes'],
];
for (const [name, segment] of wizard) {
  await step(name, async () => {
    await go(`${coursePath}/exam/${targets.exam.examType}/${segment}?examId=${targets.exam.id}`);
    await opened();
    if (!page.url().includes(`/${segment}?`)) throw new Error('Adım başka sayfaya yönlendirdi.');
    await show(3000);
  });
}

await step('sınav analizi', async () => {
  await go(`${coursePath}/exam/${targets.exam.examType}/analysis/${targets.exam.id}`);
  await opened('Sınav Başarı Analiz Raporu');
  await show(4000);
});

for (const label of ['PDF İndir', 'Excel İndir', 'Word İndir']) {
  await step(`rapor indirme (${label})`, async () => {
    const download = page.waitForEvent('download', { timeout: 120000 });
    download.catch(() => {});
    await click(page.getByRole('button', { name: label }).first());
    const file = await download;
    const path = `${scratch}/${file.suggestedFilename()}`;
    await file.saveAs(path);
    if ((await stat(path)).size === 0) throw new Error('İndirilen dosya boş.');
  });
}

const reports = [
  ['dönem değerlendirme', 'term-analysis', 'Dönem Analiz Raporu'],
  ['dönem karşılaştırma', 'term-comparison', 'Dönem Karşılaştırması'],
  ['MÜDEK dosyası', 'course-file', 'Ders Değerlendirme Dosyası'],
];
for (const [name, segment, heading] of reports) {
  await step(name, async () => {
    await go(`${coursePath}/${segment}`);
    await opened(heading);
    await show(4000);
  });
}

const seconds = Math.round((Date.now() - startedAt) / 1000);
const video = page.video();
await context.close();
await video.saveAs(WEBM);
await browser.close();
await rm(scratch, { recursive: true, force: true });

const outputs = [WEBM];
await rm(MP4, { force: true });
if (spawnSync('ffmpeg', ['-version']).status === 0) {
  const options = ['-y', '-loglevel', 'error', '-i', WEBM, '-c:v', 'libx264', '-preset', 'veryfast', '-crf', '23', '-pix_fmt', 'yuv420p', MP4];
  if (spawnSync('ffmpeg', options, { stdio: 'inherit' }).status === 0) outputs.push(MP4);
  else skipped.push('MP4 dönüşümü: ffmpeg hata verdi.');
} else {
  console.log('ffmpeg bulunamadı; MP4 üretilmedi.');
}

console.log(`\nVideo süresi: ${Math.floor(seconds / 60)} dk ${seconds % 60} sn`);
for (const file of outputs) console.log(`  ${file.slice(ROOT.length)}  ${(await stat(file)).size} bayt`);
console.log(skipped.length ? `Atlanan adımlar:\n  ${skipped.join('\n  ')}` : 'Atlanan adım yok.');
