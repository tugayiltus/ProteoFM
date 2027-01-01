#!/usr/bin/env bash
# Joins the pages of the user guide to one combined.md and one combined.pdf (A4) for each language.
#   tools/build-user-guide.sh                   writes both into artifacts/user-guide/<language>/
#   tools/build-user-guide.sh --markdown-only   writes and checks only combined.md
#   tools/build-user-guide.sh [--markdown-only] --out <folder>   writes into <folder>/<language>/
# The table in docs/user-guides/README.md gives the languages and the order of the pages. Screenshots belong into
# docs/user-guides/images, because web/src/i18n/guides.test.ts takes every entry of a language folder for a page.
# Ends with 1 and writes nothing when a page, a link, an anchor or an image is wrong.
# Needs node and pandoc. The PDF also needs pdfinfo (poppler), the packages in web/node_modules and the browser of Playwright.
set -euo pipefail
caller="$PWD"
cd "$(dirname "${BASH_SOURCE[0]}")/.."

usage() { echo "Usage: tools/build-user-guide.sh [--markdown-only] [--out <folder>]" >&2; exit 2; }
need() { command -v "$1" >/dev/null || { echo "$1 is missing. $2" >&2; exit 1; }; }

out="$PWD/artifacts/user-guide"
pdf=yes
while [[ $# -gt 0 ]]; do
  case "$1" in
    --markdown-only) pdf=no ;;
    --out)
      [[ -n "${2:-}" ]] || usage
      case "$2" in /*) out="$2" ;; *) out="$caller/$2" ;; esac
      shift
      ;;
    *) usage ;;
  esac
  shift
done

need node "On a Mac: brew install node"
need pandoc "On a Mac: brew install pandoc"
if [[ "$pdf" == yes ]]; then
  need pdfinfo "On a Mac: brew install poppler"
  [[ -d web/node_modules/playwright-core ]] || { echo "web/node_modules is missing. Run: npm --prefix web ci" >&2; exit 1; }
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

node --input-type=module - "$out" "$pdf" "$work" <<'NODE'
import { execFileSync } from 'node:child_process';
import { existsSync, mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { basename, dirname, join, relative, resolve } from 'node:path';
import { pathToFileURL } from 'node:url';

const [out, pdf, work] = process.argv.slice(2);
const GUIDES = resolve('docs/user-guides');
const IMAGES = join(GUIDES, 'images');
const NOTE = '<!-- Written by tools/build-user-guide.sh. Change the pages, not this file. -->';
const TITLE = 'ProteoFM';
/** A4 in points, and how far a converter may round it. */
const A4 = [595.28, 841.89];
const ROUNDING = 1;
const STYLE = `<style>
@page { size: A4; margin: 20mm 18mm; }
html { font: 11pt/1.5 "Helvetica Neue", Arial, "Liberation Sans", sans-serif; color: #1a1a1a; }
body { max-width: none; margin: 0; padding: 0; }
h1 { break-before: page; }
h1, h2, h3 { break-after: avoid; }
tr, img { break-inside: avoid; }
img { max-width: 100%; max-height: 110mm; border: 0.5pt solid #bbb; }
table { display: table; width: 100%; border-collapse: collapse; }
th, td { padding: 4pt 6pt; border: 0.5pt solid #999; text-align: left; vertical-align: top; }
</style>
`;

const faults = [];
const read = (file) => readFileSync(file, 'utf8');
const short = (file) => relative(process.cwd(), file);
const isOutside = (target) => /^(?:https?:|mailto:)/i.test(target) && !/^https?:\/\/(?:localhost|127\.0\.0\.1|\[::1\])(?=[:/?#]|$)/i.test(target);

/** Applies a change to everything except code, where a link or a heading is only an example. */
const outsideCode = (text, change) =>
  text.split(/(^(?:```|~~~)[^]*?^(?:```|~~~)[^\n]*$|`[^`\n]+`)/m).map((part, at) => (at % 2 === 1 ? part : change(part))).join('');

/** Gives each heading the anchor that GitHub and pandoc give it: the second of two equal ones ends with -1. */
function anchors() {
  const used = new Set();
  return (heading) => {
    const plain = heading.replace(/!?\[([^\]]*)\]\([^)]*\)/g, '$1').replace(/[*`]/g, '');
    const base = plain.trim().toLowerCase().replace(/[^\p{L}\p{M}\p{N}_\- ]/gu, '').replaceAll(' ', '-');
    let anchor = base;
    for (let next = 1; used.has(anchor); next += 1) anchor = `${base}-${next}`;
    used.add(anchor);
    return anchor;
  };
}

function headings(text) {
  const prose = text.replace(/^(?:```|~~~)[^]*?^(?:```|~~~)[^\n]*$/gm, '');
  return [...prose.matchAll(/^(#{1,6}) +(.+?)(?: +#+)? *$/gm)].map(([, marks, title]) => ({ level: marks.length, title }));
}

/** The pages of each language, in the order of the rows of the table. */
function tableOfPages() {
  const rows = read(join(GUIDES, 'README.md')).split('\n').filter((line) => line.startsWith('|'))
    .map((line) => [...line.matchAll(/\]\(([a-z]{2})\/([^)/]+\.md)\)/g)]).filter((links) => links.length > 0);
  const languages = new Map();
  for (const links of rows) {
    if (new Set(links.map(([, , page]) => page)).size !== 1) faults.push(`docs/user-guides/README.md: one row names different pages: ${links.map((link) => link[0]).join(' ')}`);
    for (const [, language, page] of links) languages.set(language, [...(languages.get(language) ?? []), page]);
  }
  const folders = readdirSync(GUIDES, { withFileTypes: true }).filter((entry) => entry.isDirectory() && /^[a-z]{2}$/.test(entry.name));
  for (const { name } of folders) if (!languages.has(name)) faults.push(`docs/user-guides/README.md: the language ${name} is missing`);
  if (languages.size === 0) faults.push('docs/user-guides/README.md: the table names no page');
  for (const [language, pages] of languages) {
    if (pages.length !== rows.length) faults.push(`docs/user-guides/README.md: ${language} has ${pages.length} of ${rows.length} pages`);
    if (new Set(pages).size !== pages.length) faults.push(`docs/user-guides/README.md: ${language} names a page twice`);
    for (const page of pages) if (!existsSync(join(GUIDES, language, page))) faults.push(`docs/user-guides/README.md: ${language}/${page} does not exist`);
    if (!existsSync(join(GUIDES, language))) continue;
    for (const file of readdirSync(join(GUIDES, language))) {
      if (file.endsWith('.md') && !pages.includes(file)) faults.push(`docs/user-guides/README.md: ${language}/${file} is missing`);
    }
  }
  return languages;
}

/** Joins the pages of one language. Links between them become links inside the document. */
function combine(language, names, folder) {
  const anchorInAll = anchors();
  const pages = names.map((name) => {
    const file = join(GUIDES, language, name);
    const text = read(file).trim();
    const anchorInPage = anchors();
    const found = headings(text);
    if (found[0]?.level !== 1 || found.filter(({ level }) => level === 1).length !== 1) faults.push(`${short(file)}: needs exactly one title, as its first heading`);
    // A link names the anchor in its page. In the whole document the same heading can have another one.
    const moved = new Map(found.map(({ title }) => [anchorInPage(title), anchorInAll(title)]));
    return { file, text, moved };
  });

  const target = (page, link, isImage) => {
    if (isOutside(link)) {
      if (isImage) faults.push(`${short(page.file)}: the image is not in the project: ${link}`);
      return link;
    }
    const [path, anchor] = link.split('#').map((part) => decodeURIComponent(part));
    const file = path === '' ? page.file : resolve(dirname(page.file), path);
    if (isImage) {
      if (!existsSync(file)) faults.push(`${short(page.file)}: the image does not exist: ${link}`);
      return encodeURI(relative(folder, file));
    }
    const other = pages.find((candidate) => candidate.file === file);
    const place = anchor ? other?.moved.get(anchor) : other?.moved.values().next().value;
    if (place === undefined) faults.push(`${short(page.file)}: the link leads to nothing in this guide: ${link}`);
    return `#${place}`;
  };
  const parts = pages.map((page) => outsideCode(page.text, (prose) =>
    prose.replace(/(!?)\[([^\]]*)\]\(([^)\s]+)((?:\s+"[^"]*")?)\)/g, (_, mark, label, link, title) =>
      `${mark}[${label}](${target(page, link, mark === '!')}${title})`)));
  return { text: `${[NOTE, ...parts].join('\n\n')}\n`, expected: pages.flatMap(({ moved }) => [...moved.values()]) };
}

const attributes = (html, tag, name) =>
  [...html.matchAll(new RegExp(`<${tag}\\b[^>]*?\\s${name}="([^"]*)"`, 'g'))].map(([, value]) => value.replaceAll('&amp;', '&'));

/** Compares the document with what pandoc makes of it, because pandoc gives the anchors of the PDF. */
function check(language, { text, expected }, folder) {
  const html = execFileSync('pandoc', ['--from=gfm', '--to=html'], { input: text, encoding: 'utf8' });
  const ids = attributes(html, 'h[1-6]', 'id');
  if (ids.join('\n') !== expected.join('\n')) faults.push(`${language}: pandoc gives other anchors: ${ids.filter((id) => !expected.includes(id)).join(', ') || 'another order or number'}`);
  const known = new Set(attributes(html, '[a-z][a-z0-9]*', 'id'));
  for (const link of attributes(html, 'a', 'href')) {
    if (!isOutside(link) && !(link.startsWith('#') && known.has(decodeURIComponent(link.slice(1))))) faults.push(`${language}: a link of combined.md leads to nothing: ${link}`);
  }
  const images = attributes(html, 'img', 'src').map((source) => resolve(folder, decodeURIComponent(source)));
  for (const image of images) if (!existsSync(image)) faults.push(`${language}: an image of combined.md does not exist: ${short(image)}`);
  return images;
}

function stopAtFaults() {
  if (faults.length === 0) return;
  for (const fault of new Set(faults)) console.error(fault);
  console.error(`User guide: ${new Set(faults).size} faults, nothing written.`);
  process.exit(1);
}

async function print(guides) {
  const { chromium } = createRequire(resolve('web/package.json'))('playwright-core');
  const browser = await chromium.launch().catch((error) => {
    console.error(`The browser of Playwright does not start. If it is missing: cd web && npx playwright install chromium\n${error.message}`);
    process.exit(1);
  });
  try {
    for (const { language, folder } of guides) {
      const style = join(work, 'style.html');
      const html = join(work, `${language}.html`);
      const file = join(folder, 'combined.pdf');
      writeFileSync(style, STYLE);
      execFileSync('pandoc', ['--from=gfm', '--to=html', '--standalone', '--embed-resources', '--toc', '--toc-depth=2',
        `--metadata=lang:${language}`, `--metadata=pagetitle:${TITLE}`, `--include-in-header=${style}`, `--resource-path=${folder}`,
        `--output=${html}`, join(folder, 'combined.md')], { stdio: 'inherit' });
      const page = await browser.newPage();
      await page.goto(pathToFileURL(html).href);
      await page.pdf({ path: file, preferCSSPageSize: true, tagged: true, outline: true });
      await page.close();

      const info = execFileSync('pdfinfo', [file], { encoding: 'utf8' });
      const size = /^Page size:\s+([\d.]+) x ([\d.]+)/m.exec(info)?.slice(1).map(Number) ?? [];
      if (size.length !== A4.length || size.some((length, at) => Math.abs(length - A4[at]) > ROUNDING)) throw new Error(`${file} is not A4: ${size.join(' x ')}`);
      console.log(`${file}: ${/^Pages:\s+(\d+)/m.exec(info)?.[1]} pages, A4`);
    }
  } finally {
    await browser.close();
  }
}

const languages = tableOfPages();
stopAtFaults();
const guides = [...languages].map(([language, names]) => {
  const folder = join(out, language);
  const combined = combine(language, names, folder);
  return { language, names, folder, combined, images: check(language, combined, folder) };
});
const shown = new Set(guides.flatMap(({ images }) => images));
if (existsSync(IMAGES)) {
  for (const entry of readdirSync(IMAGES, { recursive: true, withFileTypes: true })) {
    const file = join(entry.parentPath, entry.name);
    if (entry.isFile() && !entry.name.startsWith('.') && !shown.has(file)) faults.push(`${short(file)}: no page shows this image`);
  }
}
stopAtFaults();
for (const { names, folder, combined } of guides) {
  mkdirSync(folder, { recursive: true });
  writeFileSync(join(folder, 'combined.md'), combined.text);
  console.log(`${join(folder, 'combined.md')}: ${names.map((name) => basename(name, '.md')).join(', ')}`);
}
if (pdf === 'yes') await print(guides);
NODE
