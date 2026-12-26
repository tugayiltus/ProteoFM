#!/usr/bin/env node
// Holds the English technical contract (ADR-0028). Prints file, line and reason for every breach, and ends with 1 if there is one.
// Reads the files that Git knows or would add. Usage: node tools/naming-scan.mjs
import { execFileSync } from 'node:child_process';
import { readFileSync } from 'node:fs';
import { extname, join, matchesGlob } from 'node:path';
import { pathToFileURL } from 'node:url';
import { movedPages, movedTrialPages, plannedPages } from '../web/src/oldAddresses.ts';

const ROOT = join(import.meta.dirname, '..');
const BINARY = new Set(['.png', '.ttf', '.ico', '.woff2']);

/**
 * What may break a rule, and why. `texts` frees only what stands between quotation marks, `values` the values of a JSON file
 * but not its keys, and `all` the whole file. Old addresses stay forbidden, except where `oldAddresses` is set.
 */
export const exceptions = [
  { files: ['web/src/oldAddresses.ts'], frees: 'all', oldAddresses: true, reason: 'The table of old addresses.' },
  { files: ['web/src/routes.test.tsx', 'tools/naming-scan.test.mjs', 'tools/test-deployment.sh'], frees: 'texts', oldAddresses: true, reason: 'Tests of the old addresses and of this scan.' },
  { files: ['tools/naming-scan.mjs'], frees: 'all', reason: 'The list of Turkish words.' },
  { files: ['docs/adr/0028-*.md'], frees: 'none', oldAddresses: true, reason: 'Explains the old addresses with examples.' },
  { files: ['web/src/i18n/locales/*.json', 'branding/brand.json'], frees: 'values', reason: 'Texts of the interface and of the brand.' },
  { files: ['src/ProteoFM.Modules/**/*-{texts,mails,pdf}.json'], frees: 'values', reason: 'Texts of mails, reports, imports and PDF files.' },
  { files: ['docs/user-guides/{tr,de,fr,es}/**'], frees: 'all', reason: 'Guides in the language of the reader.' },
  { files: ['web/**/*.test.{ts,tsx}', 'web/{test,e2e,live}/**', 'tests/**/*.cs'], frees: 'texts', reason: 'Test data: names, search, sorting, CSV, mails and PDF in Turkish.' },
  { files: ['web/src/features/categories/attributes.ts'], frees: 'all', reason: 'Turns letters of other languages into plain ones.' },
  { files: ['tools/dashboard.py'], frees: 'all', reason: 'A local page for the owner. It is no part of the product.' },
];

/** Names that may stand everywhere: the owner, languages, and the links to a guide in the language of the reader. */
const NAMES = /Tugay İLTUŞ|Türkçe|Français|\[(?:aç|öffnen)\]/g;

/** JSON fields whose names another standard gives. */
const FOREIGN_FIELDS = new Set(['logout_token']); // OpenID Connect Back-Channel Logout.

/** Turkish words of this trade, without Turkish letters. A word counts with the usual endings, for example `talepler`. */
const WORDS = [
  'aciklama', 'acil', 'adres', 'akis', 'aktivite', 'alan', 'ariza', 'arama', 'atama', 'ayar', 'baglanti', 'bakim', 'baslangic', 'baslik',
  'bekleyen', 'bildirim', 'bilgi', 'bina', 'birim', 'bitis', 'bolum', 'bulgu', 'butce', 'calisan', 'cihaz', 'cikis', 'davet', 'deger',
  'degistir', 'denetim', 'departman', 'depo', 'deneme', 'dogrulama', 'dosya', 'durum', 'durus', 'duzenle', 'eklenti', 'ekip', 'emir', 'emri',
  'emirleri', 'entegrasyon', 'etiket', 'eposta', 'fatura', 'firma', 'fiyat', 'gecmis', 'gecersiz', 'giris', 'gorev', 'gorusme', 'guncelle',
  'guvenilirlik', 'guvenlik', 'hata', 'hizmet', 'ilerleme', 'islem', 'istek', 'iptal', 'izin', 'kapali', 'karsilastir', 'katil', 'kategori',
  'kaydet', 'kayit', 'kimlik', 'kisi', 'kod', 'kontrol', 'konum', 'kritik', 'kullanici', 'kurulus', 'lokasyon', 'maliyet', 'mesaj', 'miktar',
  'musteri', 'oda', 'olay', 'olcum', 'olustur', 'onay', 'oncelik', 'oturum', 'parca', 'parola', 'plani', 'prosedur', 'rapor', 'sablon', 'saat',
  'sahibi', 'satinalma', 'sayac', 'sayfa', 'servis', 'sifre', 'silindi', 'sonuc', 'sorgu', 'sorumlu', 'sozlesme', 'stok', 'takvim',
  'talep', 'tamamlandi', 'tarih', 'tarama', 'tedarikci', 'tesis', 'toplam', 'tur', 'uye', 'uyari', 'varlik', 'veri', 'yazdir', 'yeni', 'yetki',
  'yonetici', 'yonetim', 'zorunlu',
];
const TURKISH = new RegExp(`^(?:${WORDS.join('|')})(?:l[ae]r)?(?:[iu]|[iu]n|s[iu]|n[iu]n|l[iu])?$`);
const PLAIN = { ç: 'c', ğ: 'g', ı: 'i', ö: 'o', ş: 's', ü: 'u' };

const plain = (word) => word.replace(/İ/g, 'i').toLowerCase().replace(/[çğıöşü]/g, (letter) => PLAIN[letter]);
const escape = (text) => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
const oldPaths = [...movedPages, ...movedTrialPages, ...plannedPages]
  .map(({ from }) => from.split('/').map((part) => (part.startsWith(':') ? '[^/\\s]+' : escape(part))).join('/'));
const OLD_ADDRESS = new RegExp(`(?:(?<=://[\\w.:-]+)|(?<![\\w-]))(?:${oldPaths.sort((a, b) => b.length - a.length).join('|')})(?![\\w-])`);

const KEY = /^[A-Za-z][A-Za-z0-9]*(?:[._][a-z][A-Za-z0-9]*)*$/;
const CAMEL = /^[a-z][A-Za-z0-9]*$/;
const SNAKE = /^[a-z][a-z0-9]*(?:_[a-z0-9]+)*$/;
const CODE = /^[a-z][a-z0-9_]*(?:\.[a-z][a-z0-9_]*)*$/;
/** Longer names are cut for PostgreSQL, sometimes right behind a `_`. */
const LONGEST_NAME = 62;
const SEGMENT = /^(?:\{[a-z][A-Za-z0-9]*\}|[a-z0-9]+(?:-[a-z0-9]+)*)$/;

/** Turkish words in a text, each with its place. Finds `isEmriDurumu`, `is_emri` and `İş emri`. */
export function turkishWords(text) {
  const found = [];
  for (const { 0: run, index } of text.matchAll(/[\p{L}\p{M}]+/gu)) {
    if (/[çğıöşüÇĞİÖŞÜ]/.test(run)) {
      found.push({ word: run, index });
      continue;
    }
    for (const part of run.matchAll(/\p{Lu}?[^\p{Lu}]+|\p{Lu}+(?!\p{Ll})/gu)) {
      if (TURKISH.test(plain(part[0]))) found.push({ word: part[0], index: index + part.index });
    }
  }
  return found;
}

/** Whether a place in a line of code stands between quotation marks. */
function isQuoted(line, index) {
  let mark = '';
  for (let at = 0; at < index; at += 1) {
    if (line[at] === '\\') at += 1;
    else if (mark === '' && /["'`]/.test(line[at])) mark = line[at];
    else if (line[at] === mark) mark = '';
  }
  return mark !== '';
}

function* keysOf(value) {
  if (value === null || typeof value !== 'object') return;
  for (const [key, inner] of Object.entries(value)) {
    if (!Array.isArray(value)) yield key;
    yield* keysOf(inner);
  }
}

function* fieldsOf(value) {
  if (value === null || typeof value !== 'object') return;
  if (!Array.isArray(value) && typeof value.properties === 'object') yield* Object.keys(value.properties);
  for (const inner of Object.values(value)) yield* fieldsOf(inner);
}

/** The breaches in one file: `{ file, line, reason }`. */
export function scan(file, text) {
  const breaches = [];
  const report = (line, reason) => breaches.push({ file, line, reason });
  const lineOf = (part) => text.slice(0, Math.max(0, text.indexOf(part))).split('\n').length;
  const exception = exceptions.find(({ files }) => files.some((pattern) => matchesGlob(file, pattern)));
  const frees = exception?.frees ?? 'none';

  if (!/^[\x21-\x7e]+$/.test(file)) report(0, 'the path holds other characters than plain ASCII');
  for (const { word } of turkishWords(file)) report(0, `Turkish word in the path: ${word}`);

  text.replace(NAMES, (name) => '-'.repeat(name.length)).split('\n').forEach((line, index) => {
    const address = exception?.oldAddresses ? null : OLD_ADDRESS.exec(line);
    if (address) report(index + 1, `old address: ${address[0]}`);
    if (frees === 'all' || frees === 'values') return;
    for (const { word, index: place } of turkishWords(line)) {
      if (frees !== 'texts' || !isQuoted(line, place)) report(index + 1, `Turkish word: ${word}`);
    }
  });

  if (frees === 'values') {
    for (const key of new Set(keysOf(JSON.parse(text)))) {
      if (!KEY.test(key) || turkishWords(key).length > 0) report(lineOf(`"${key}"`), `key of a text: ${key}`);
    }
  }
  if (file.endsWith('openapi.json')) {
    const contract = JSON.parse(text);
    for (const field of new Set(fieldsOf(contract))) {
      if (!CAMEL.test(field) && !FOREIGN_FIELDS.has(field)) report(lineOf(`"${field}"`), `JSON field is not camelCase: ${field}`);
    }
    for (const path of Object.keys(contract.paths ?? {})) {
      if (!path.slice(1).split('/').every((part) => SEGMENT.test(part))) report(lineOf(`"${path}"`), `address is not kebab-case: ${path}`);
    }
  }
  if (matchesGlob(file, 'src/ProteoFM.Migrator/Migrations/*.cs') && !file.endsWith('.Designer.cs')) {
    const named = /\b(?:name|table|schema|column|newName|principalTable|principalColumn): "([^"]*)"|^\s+(\w+) = table\.Column</gm;
    for (const match of text.matchAll(named)) {
      const name = match[1] ?? match[2];
      if (!SNAKE.test(name.length >= LONGEST_NAME ? name.replace(/_$/, '') : name)) report(text.slice(0, match.index).split('\n').length, `database name is not snake_case: ${name}`);
    }
  }
  if (matchesGlob(file, 'src/**/*.cs')) {
    for (const match of text.matchAll(/(?:RejectionKind\.\w+,|\.Audit\(|\.Enqueue\()\s*"([^"]*)"/g)) {
      if (!CODE.test(match[1])) report(text.slice(0, match.index).split('\n').length, `code is not lowercase words with dots and _: ${match[1]}`);
    }
  }
  return breaches;
}

function main() {
  const files = execFileSync('git', ['ls-files', '-z', '--cached', '--others', '--exclude-standard', '--deduplicate'], { cwd: ROOT, encoding: 'utf8' })
    .split('\0').filter((file) => file !== '' && !BINARY.has(extname(file)));
  const breaches = files.flatMap((file) => scan(file, readFileSync(join(ROOT, file), 'utf8')));
  for (const { file, line, reason } of breaches) console.error(`${file}:${line}: ${reason}`);
  console.log(`Naming scan: ${files.length} files, ${breaches.length} breaches.`);
  process.exitCode = breaches.length === 0 ? 0 : 1;
}

if (import.meta.url === pathToFileURL(process.argv[1] ?? '').href) main();
