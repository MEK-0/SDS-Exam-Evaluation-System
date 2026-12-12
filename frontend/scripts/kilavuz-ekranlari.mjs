// Demo yığınında rol başına kılavuz ekran görüntülerini (1440x900, vurgulu) üretir; --rol=<ad> ile tek rol çalışır.
import { rm } from 'node:fs/promises';
import { chromium } from 'playwright';
import { BASE, USERS, OUTPUT, api, createRecorder, disableTour, forbiddenCount, loginApi, prepareOutput, viewport } from './kilavuz-ortak.mjs';
import { runSystemAdmin } from './kilavuz-sistem.mjs';
import { runDean } from './kilavuz-dekan.mjs';
import { runHead } from './kilavuz-baskan.mjs';
import { runInstructor } from './kilavuz-hoca.mjs';
import { runAssistant } from './kilavuz-yardimci.mjs';

const only = process.argv.find(item => item.startsWith('--rol='))?.slice(6);
await prepareOutput();
if (!only) {
  await rm(OUTPUT, { recursive: true, force: true });
  await prepareOutput();
}

for (const username of Object.values(USERS)) await disableTour(username);

const browser = await chromium.launch();
const context = await browser.newContext({ baseURL: BASE, viewport, locale: 'tr-TR', acceptDownloads: true });
context.setDefaultTimeout(15000);
const page = await context.newPage();
const recorder = createRecorder(page);
const tools = { page, ...recorder, api, loginApi, disableTour };

const sections = [
  ['sistem', runSystemAdmin],
  ['dekan', runDean],
  ['hoca', runInstructor],
  ['baskan', runHead],
  ['yardimci', runAssistant],
];
for (const [name, run] of sections) {
  if (only && only !== name) continue;
  console.log(`> ${name}`);
  await recorder.step(name, () => run(tools));
}

await browser.close();
console.log(`\nÜretilen görüntü: ${recorder.taken.length} (gerçek ad denetimi: ${forbiddenCount} ad)`);
console.log(recorder.taken.join('\n'));
console.log(recorder.skipped.length ? `\nAtlanan adımlar:\n  ${recorder.skipped.join('\n  ')}` : '\nAtlanan adım yok.');
