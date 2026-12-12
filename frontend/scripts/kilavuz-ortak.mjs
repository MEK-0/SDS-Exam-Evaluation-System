// Kılavuz ekran görüntüsü betikleri için ortak yardımcılar: demo bilgileri, gerçek ad taraması, vurgulu ekran görüntüsü.
import { mkdir, readFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';

export const ROOT = fileURLToPath(new URL('../..', import.meta.url));
export const OUTPUT = `${ROOT}docs/kullanici-kilavuzlari/gorseller`;
export const viewport = { width: 1440, height: 900 };

const vars = Object.fromEntries(
  (await readFile(`${ROOT}.demo/vars`, 'utf8'))
    .split('\n')
    .filter(line => line.includes('='))
    .map(line => [line.slice(0, line.indexOf('=')), line.slice(line.indexOf('=') + 1)]),
);
export const BASE = process.env.SDS_DEMO_URL ?? `http://127.0.0.1:${vars.SDS_WEB_PORT}`;
export const PASSWORD = vars.SDS_DEMO_PASSWORD;

const catalog = JSON.parse(await readFile(`${ROOT}test-data/bologna/bologna-demo-anonim.json`, 'utf8'));
const coordinatorOf = code => catalog.courses.find(course => course.code === code).coordinatorUsername;

export const USERS = {
  sistem: vars.Bootstrap__AdminUsername,
  dekan: 'dekan@sds.local',
  baskan: 'bolum.baskani@sds.local',
  hoca: coordinatorOf('3301752'),
  yardimci: coordinatorOf('3301454'),
};
export const COURSES = { ana: '3301752', ikinci: '3301551', ucuncu: '3301774' };

async function loadForbiddenNames() {
  const path = `${ROOT}test-data/bologna/bologna-bilgisayar-muhendisligi.json`;
  let original;
  try {
    original = JSON.parse(await readFile(path, 'utf8'));
  } catch {
    return [];
  }
  const names = [];
  for (const instructor of original.instructors) {
    names.push(instructor.fullName.toLowerCase());
    names.push(instructor.username.split('@')[0].toLowerCase());
  }
  return names;
}
const forbiddenNames = await loadForbiddenNames();
export const forbiddenCount = forbiddenNames.length;

export async function api(path, token, { method, body } = {}) {
  const response = await fetch(`${BASE}/api${path}`, {
    method: method ?? (body ? 'POST' : 'GET'),
    headers: { 'Content-Type': 'application/json', ...(token ? { Authorization: `Bearer ${token}` } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  const payload = await response.json().catch(() => null);
  if (!response.ok) throw new Error(`${path} -> ${response.status} ${payload?.message ?? ''}`);
  return payload?.data;
}

export async function loginApi(username) {
  return (await api('/auth/login', null, { body: { username, password: PASSWORD } })).accessToken;
}

export async function disableTour(username) {
  const token = await loginApi(username);
  await api('/me/tour', token, { method: 'PUT', body: { tourDisabled: true, completedTours: [] } });
  return token;
}

export async function assertNoRealNames(page, name) {
  const text = await page.evaluate(() => {
    const fields = [...document.querySelectorAll('input, textarea')].map(item => item.value);
    return `${document.body.innerText}\n${fields.join('\n')}`.toLowerCase();
  });
  const found = forbiddenNames.filter(item => text.includes(item));
  if (found.length > 0) throw new Error(`${name}: gerçek hoca adı bulundu (${found.length}).`);
}

const highlightStyle = 'outline:2px solid #dc2626 !important;outline-offset:3px !important;border-radius:6px;';

async function applyHighlights(page, locators) {
  const handles = [];
  for (const locator of locators) {
    const handle = await locator.first().elementHandle({ timeout: 2500 }).catch(() => null);
    if (handle) handles.push(handle);
    else console.warn(`  ! vurgulanacak öğe bulunamadı: ${locator}`);
  }
  await page.evaluate(([elements, style]) => {
    elements.forEach((element, index) => {
      element.dataset.kilavuzOnce = element.getAttribute('style') ?? '';
      element.style.cssText += `;${style}`;
      const box = element.getBoundingClientRect();
      const badge = document.createElement('div');
      badge.dataset.kilavuzRozet = '1';
      badge.textContent = String(index + 1);
      badge.style.cssText = [
        'position:absolute', 'z-index:2147483647', 'width:22px', 'height:22px', 'border-radius:11px',
        'background:#dc2626', 'color:#fff', 'font:700 13px/22px system-ui,sans-serif', 'text-align:center',
        `left:${Math.max(0, box.left + window.scrollX - 12)}px`, `top:${Math.max(0, box.top + window.scrollY - 12)}px`,
        'box-shadow:0 1px 3px rgba(0,0,0,.4)', 'pointer-events:none',
      ].join(';');
      document.body.appendChild(badge);
    });
  }, [handles, highlightStyle]);
  return handles;
}

async function clearHighlights(page, handles) {
  await page.evaluate(elements => {
    document.querySelectorAll('[data-kilavuz-rozet]').forEach(item => item.remove());
    for (const element of elements) {
      element.setAttribute('style', element.dataset.kilavuzOnce ?? '');
      delete element.dataset.kilavuzOnce;
    }
  }, handles);
}

export function createRecorder(page) {
  const skipped = [];
  const taken = [];

  async function settle() {
    await page.waitForLoadState('networkidle');
    await page.getByText(/(yükleniyor|kontrol ediliyor)\.\.\./i).first().waitFor({ state: 'hidden' }).catch(() => {});
    await page.waitForTimeout(500);
  }

  async function shot(name, { highlight = [], fullPage = false, scroll, scrollStart } = {}) {
    await settle();
    if (scrollStart) {
      await scrollStart.first().evaluate(element => element.scrollIntoView({ block: 'start' }));
      await page.waitForTimeout(300);
    }
    if (scroll) {
      await scroll.first().scrollIntoViewIfNeeded();
      await page.waitForTimeout(300);
    }
    await assertNoRealNames(page, name);
    const handles = highlight.length > 0 ? await applyHighlights(page, highlight) : [];
    await page.screenshot({ path: `${OUTPUT}/${name}.png`, fullPage });
    if (handles.length > 0) await clearHighlights(page, handles);
    taken.push(name);
  }

  async function step(name, action) {
    try {
      await action();
    } catch (error) {
      skipped.push(`${name}: ${error.message.split('\n')[0]}`);
    }
  }

  async function closeDialog() {
    const close = page.getByRole('button', { name: 'Pencereyi kapat' });
    if (await close.count()) await close.first().click();
    await page.waitForTimeout(200);
  }

  async function open(path) {
    await closeDialog();
    await page.evaluate(target => {
      window.history.pushState({}, '', target);
      window.dispatchEvent(new PopStateEvent('popstate'));
    }, path);
    await settle();
  }

  async function login(username) {
    await page.context().clearCookies();
    await page.goto(`${BASE}/login`);
    await page.evaluate(() => window.sessionStorage.clear());
    await page.reload();
    await page.getByLabel('E-posta').fill(username);
    await page.getByLabel('Şifre', { exact: true }).fill(PASSWORD);
    await page.getByRole('button', { name: 'Giriş Yap' }).click();
    await page.waitForURL(url => !url.pathname.startsWith('/login'));
    await settle();
  }

  return { shot, step, open, login, settle, closeDialog, skipped, taken };
}

export async function prepareOutput() {
  await mkdir(OUTPUT, { recursive: true });
}

export async function findCourse(code, year = '2026-2027') {
  const token = await loginApi(USERS.baskan);
  const courses = await api('/courses', token);
  const course = courses.find(item => item.code === code && item.academicYear === year);
  if (!course) throw new Error(`Ders bulunamadı: ${code}`);
  const exams = await api(`/courses/${course.id}/exams`, token).catch(() => []);
  return { ...course, exams };
}
