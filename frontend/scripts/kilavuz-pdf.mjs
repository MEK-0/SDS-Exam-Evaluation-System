// docs/kullanici-kilavuzlari/*.md dosyalarını HTML şablonuna çevirip Playwright ile A4, sayfa numaralı PDF üretir.
import { mkdir, readdir, readFile, rm, stat, writeFile } from 'node:fs/promises';
import { chromium } from 'playwright';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../..', import.meta.url));

const DIR = `${ROOT}docs/kullanici-kilavuzlari`;
const PDF_DIR = `${DIR}/pdf`;
const LIVE_URL = 'https://sds-selcuk.duckdns.org';
const dateText = new Date().toLocaleDateString('tr-TR', { day: 'numeric', month: 'long', year: 'numeric' });

const escapeHtml = text => text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

function inline(text) {
  return escapeHtml(text)
    .replace(/!\[([^\]]*)\]\(([^)]+)\)/g, '<figure><img src="$2" alt="$1"><figcaption>$1</figcaption></figure>')
    .replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>')
    .replace(/`([^`]+)`/g, '<code>$1</code>');
}

function slugify(text) {
  return text.toLowerCase().replace(/[^a-z0-9ğüşöçıİ]+/gi, '-').replace(/^-|-$/g, '');
}

function parseList(lines, start) {
  const items = [];
  let index = start;
  const marker = /^(\s*)(-|\d+\.)\s+(.*)$/;
  while (index < lines.length) {
    const match = marker.exec(lines[index]);
    if (!match) break;
    items.push({ indent: match[1].length, ordered: match[2] !== '-', number: Number.parseInt(match[2], 10), text: match[3] });
    index += 1;
  }
  function build(from, level) {
    const result = { ordered: items[from].ordered, start: items[from].number, items: [] };
    let cursor = from;
    while (cursor < items.length && items[cursor].indent >= level) {
      if (items[cursor].indent > level) {
        const nested = build(cursor, items[cursor].indent);
        result.items[result.items.length - 1].children = nested.list;
        cursor = nested.next;
        continue;
      }
      result.items.push({ text: items[cursor].text, children: null });
      cursor += 1;
    }
    return { list: result, next: cursor };
  }
  const tree = build(0, items[0].indent).list;
  const render = list => {
    const tag = list.ordered ? 'ol' : 'ul';
    const body = list.items.map(item => `<li>${inline(item.text)}${item.children ? render(item.children) : ''}</li>`).join('');
    const start = list.ordered && list.start > 1 ? ` start="${list.start}"` : '';
    return `<${tag}${start}>${body}</${tag}>`;
  };
  return { html: render(tree), next: index };
}

function convert(markdown) {
  const lines = markdown.split('\n');
  const html = [];
  const headings = [];
  let index = 0;
  while (index < lines.length) {
    const line = lines[index];
    if (line.trim() === '') {
      index += 1;
      continue;
    }
    const heading = /^(#{2,3})\s+(.*)$/.exec(line);
    if (heading) {
      const level = heading[1].length;
      const id = `b${headings.length}-${slugify(heading[2])}`;
      if (level === 2) headings.push({ id, text: heading[2] });
      html.push(`<h${level} id="${id}">${inline(heading[2])}</h${level}>`);
      index += 1;
      continue;
    }
    if (line.startsWith('|')) {
      const rows = [];
      while (index < lines.length && lines[index].startsWith('|')) {
        rows.push(lines[index].split('|').slice(1, -1).map(cell => cell.trim()));
        index += 1;
      }
      const [head, , ...body] = rows;
      html.push(`<table><thead><tr>${head.map(cell => `<th>${inline(cell)}</th>`).join('')}</tr></thead><tbody>${body.map(row => `<tr>${row.map(cell => `<td>${inline(cell)}</td>`).join('')}</tr>`).join('')}</tbody></table>`);
      continue;
    }
    if (/^\s*(-|\d+\.)\s+/.test(line)) {
      const parsed = parseList(lines, index);
      html.push(parsed.html);
      index = parsed.next;
      continue;
    }
    if (line.startsWith('>')) {
      const quote = [];
      while (index < lines.length && lines[index].startsWith('>')) {
        quote.push(lines[index].replace(/^>\s?/, ''));
        index += 1;
      }
      html.push(`<blockquote>${inline(quote.join(' '))}</blockquote>`);
      continue;
    }
    const paragraph = [];
    while (index < lines.length && lines[index].trim() !== '' && !/^(#{2,3}\s|\||>|\s*(-|\d+\.)\s)/.test(lines[index])) {
      paragraph.push(lines[index]);
      index += 1;
    }
    html.push(`<p>${inline(paragraph.join('<br>'))}</p>`);
  }
  return { body: html.join('\n'), headings };
}

function readFrontMatter(source) {
  const match = /^---\n([\s\S]*?)\n---\n/.exec(source);
  const meta = {};
  for (const line of (match?.[1] ?? '').split('\n')) {
    const [key, ...rest] = line.split(':');
    meta[key.trim()] = rest.join(':').trim();
  }
  return { meta, content: source.slice(match?.[0].length ?? 0) };
}

const style = `
  @page { size: A4; margin: 18mm 16mm 20mm 16mm; }
  * { box-sizing: border-box; }
  body { font-family: "Helvetica Neue", Arial, sans-serif; font-size: 10.5pt; line-height: 1.5; color: #1e293b; }
  .cover { height: 245mm; display: flex; flex-direction: column; justify-content: center; page-break-after: always; border-left: 8px solid #facc15; padding-left: 14mm; }
  .cover .org { font-size: 13pt; color: #64748b; letter-spacing: .04em; }
  .cover h1 { font-size: 30pt; margin: 6mm 0 2mm; color: #0f2942; line-height: 1.15; }
  .cover h2 { font-size: 20pt; margin: 0 0 14mm; color: #a16207; font-weight: 600; border: 0; }
  .cover dl { display: grid; grid-template-columns: 32mm 1fr; gap: 3mm 4mm; font-size: 11.5pt; margin: 0; }
  .cover dt { color: #64748b; } .cover dd { margin: 0; font-weight: 600; }
  .toc { page-break-after: always; }
  .toc h2 { margin-top: 0; }
  .toc ol { padding-left: 0; list-style: none; font-size: 11.5pt; }
  .toc li { padding: 2.2mm 0; border-bottom: 1px dotted #cbd5e1; }
  .toc a { color: #0f2942; text-decoration: none; }
  h2 { font-size: 16pt; color: #0f2942; margin: 9mm 0 3mm; padding-bottom: 1.5mm; border-bottom: 2px solid #facc15; break-after: avoid; }
  h3 { font-size: 12.5pt; color: #0f2942; margin: 6mm 0 2mm; break-after: avoid; }
  p { margin: 2mm 0; }
  ul, ol { margin: 2mm 0 2mm 0; padding-left: 7mm; }
  li { margin: 1mm 0; }
  figure { margin: 4mm 0; break-inside: avoid; text-align: center; }
  figure img { max-width: 100%; border: 1px solid #cbd5e1; border-radius: 4px; }
  figcaption { font-size: 8.5pt; color: #64748b; margin-top: 1mm; }
  table { width: 100%; border-collapse: collapse; margin: 3mm 0; font-size: 9.5pt; break-inside: avoid; }
  th, td { border: 1px solid #cbd5e1; padding: 2mm 2.5mm; text-align: left; vertical-align: top; }
  th { background: #fef9c3; }
  blockquote { margin: 3mm 0; padding: 2.5mm 4mm; background: #f1f5f9; border-left: 4px solid #94a3b8; color: #334155; break-inside: avoid; }
  code { background: #f1f5f9; padding: 0 1mm; border-radius: 2px; }
`;

function page({ meta, body, headings }) {
  const toc = headings.map(item => `<li><a href="#${item.id}">${escapeHtml(item.text)}</a></li>`).join('');
  return `<!DOCTYPE html><html lang="tr"><head><meta charset="utf-8"><title>${escapeHtml(meta.baslik)}</title><style>${style}</style></head><body>
<section class="cover">
  <div class="org">Selçuk Üniversitesi · Teknoloji Fakültesi</div>
  <h1>Sınav Değerlendirme Sistemi</h1>
  <h2>${escapeHtml(meta.baslik)}</h2>
  <dl><dt>Rol</dt><dd>${escapeHtml(meta.rol)}</dd><dt>Tarih</dt><dd>${dateText}</dd><dt>Canlı adres</dt><dd>${LIVE_URL}</dd></dl>
</section>
<section class="toc"><h2>İçindekiler</h2><ol>${toc}</ol></section>
${body}
</body></html>`;
}

const files = (await readdir(DIR)).filter(name => name.endsWith('-kilavuzu.md')).sort();
await rm(PDF_DIR, { recursive: true, force: true });
await mkdir(PDF_DIR, { recursive: true });

const browser = await chromium.launch();
const context = await browser.newContext();
const results = [];
for (const name of files) {
  const { meta, content } = readFrontMatter(await readFile(`${DIR}/${name}`, 'utf8'));
  const { body, headings } = convert(content);
  const htmlPath = `${DIR}/.${name.replace('.md', '')}.html`;
  await writeFile(htmlPath, page({ meta, body, headings }));
  const target = await context.newPage();
  await target.goto(`file://${htmlPath}`);
  await target.waitForLoadState('networkidle');
  const pdfPath = `${PDF_DIR}/${name.replace('.md', '.pdf')}`;
  await target.pdf({
    path: pdfPath,
    format: 'A4',
    printBackground: true,
    displayHeaderFooter: true,
    headerTemplate: '<span></span>',
    footerTemplate: `<div style="width:100%;font-size:8px;color:#64748b;padding:0 16mm;display:flex;justify-content:space-between;font-family:Arial,sans-serif"><span>SDS — ${escapeHtml(meta.baslik)}</span><span>Sayfa <span class="pageNumber"></span> / <span class="totalPages"></span></span></div>`,
    margin: { top: '18mm', bottom: '20mm', left: '16mm', right: '16mm' },
  });
  await target.close();
  await rm(htmlPath, { force: true });
  const pdf = (await readFile(pdfPath)).toString('latin1');
  const pages = (pdf.match(/\/Type\s*\/Page[^s]/g) ?? []).length;
  results.push(`${pdfPath.slice(ROOT.length)}  ${pages} sayfa  ${Math.round((await stat(pdfPath)).size / 1024)} KB`);
}
await browser.close();
console.log(results.join('\n'));
