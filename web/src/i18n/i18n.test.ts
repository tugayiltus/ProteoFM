import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import { pictureProblems, problemsOf, type Catalogues, type Tree } from '../../test/catalogues';
import en from './locales/en.json';
import { LOCALES, chooseLocale, isLocale, startI18n, type Locale } from './index';

// Only the server of an identity provider gets this one.
const notForPeople = 'auth.logout_token_invalid';

const root = join(import.meta.dirname, '../../..');
const read = (locale: string) =>
  JSON.parse(readFileSync(join(import.meta.dirname, `locales/${locale}.json`), 'utf8')) as Tree;
const catalogues = () => Object.fromEntries(LOCALES.map((locale) => [locale, read(locale)])) as Catalogues;
/** The five languages with one text changed. Without a text the key goes away. */
const broken = (locale: Locale, key: string, text?: string): Catalogues => {
  const { [key]: _old, ...others } = SAMPLE[locale];
  return { ...SAMPLE, [locale]: text === undefined ? others : { ...others, [key]: text } };
};
const SAMPLE: Catalogues = {
  en: { open: 'Open the page of {{name}}', days_one: '{{count}} day', days_other: '{{count}} days' },
  tr: { open: '{{name}} için bir sayfa açın', days_one: '{{count}} gün', days_other: '{{count}} gün' },
  de: { open: 'Die Seite von {{name}} öffnen', days_one: '{{count}} Tag', days_other: '{{count}} Tage' },
  fr: { open: 'Ouvrir la page pour {{name}}', days_one: '{{count}} jour', days_many: '{{count}} jours', days_other: '{{count}} jours' },
  es: { open: 'Abrir la página para {{name}}', days_one: '{{count}} día', days_many: '{{count}} días', days_other: '{{count}} días' },
};

test('the texts of the client are complete in the five languages, and each in its own', () => {
  expect(problemsOf(catalogues())).toEqual([]);
});

test('a French sign never stands alone at the start of a line', () => {
  const textsOf = (value: Tree[string]): string[] => (typeof value === 'string' ? [value] : Object.values<Tree[string]>(value).flatMap(textsOf));
  expect(textsOf(read('fr')).filter((text) => / [:;?!»%]|« /.test(text))).toEqual([]);
});

test.each([
  ['Mail/account-mails.json', []],
  ['Mail/notification-mails.json', []],
  ['Importing/import-texts.json', []],
  ['Reports/export-texts.json', []],
  ['WorkOrders/work-order-pdf.json', ['timeFormat']],
  ['Inspections/inspection-pdf.json', ['timeFormat', 'dateFormat']],
])('the texts of the server in %s are complete in the five languages, and each in its own', (file, formats) => {
  const trees = JSON.parse(readFileSync(join(root, 'src/ProteoFM.Modules', file), 'utf8')) as Catalogues;
  expect(Object.keys(trees).sort()).toEqual([...LOCALES].sort());
  expect(problemsOf(trees, formats)).toEqual([]);
});

test.each([
  ['a missing key', broken('de', 'open'), ['de open: missing key']],
  ['a key that English lacks', broken('de', 'shut', 'Zu'), ['de shut: unknown key']],
  ['an empty text', broken('es', 'days_one', ' '), ['es days_one: empty text', 'es days_one: other placeholders than in English']],
  ['another placeholder', broken('fr', 'open', 'Ouvrir la page pour {{person}}'), ['fr open: other placeholders than in English']],
  ['a missing plural form', broken('fr', 'days_many'), ['fr days: missing plural form many']],
  ['a text of another language', broken('de', 'open', 'You open the page with {{name}}'), ['de open: reads like en']],
  ['a copied text', broken('es', 'open', 'Ouvrir la page pour {{name}}'), ['fr open: the same text as in es', 'es open: the same text as in fr', 'es open: reads like fr']],
  ['Turkish letters', broken('en', 'open', '{{name}} sayfası'), ['en open: letters of Turkish']],
])('the check of the texts finds %s', (_problem, trees, expected) => {
  expect(problemsOf(SAMPLE)).toEqual([]);
  expect(problemsOf(trees)).toEqual(expected);
});

test('the pictures of the client carry no words, or have a variant for each language', () => {
  const source = join(root, 'web/src');
  const files = readdirSync(source, { recursive: true, encoding: 'utf8' });
  expect(pictureProblems(files, (file) => readFileSync(join(source, file), 'utf8'))).toEqual([]);
});

test('the check of the pictures finds a missing variant, words for everybody and a wrong place', () => {
  const words = '<svg><text>Open work</text></svg>';
  const drawing = '<svg><path d="M0 0h1"/></svg>';
  const all = LOCALES.map((locale) => `pictures/welcome.${locale}.png`);
  const check = (files: string[], content = drawing) => pictureProblems(files, () => content);

  expect(check([...all, 'pictures/empty.svg', 'App.tsx'])).toEqual([]);
  expect(check(all.filter((file) => !file.includes('.fr.')))).toEqual(['welcome: missing picture for fr']);
  expect(check(['pictures/empty.svg'], words)).toEqual(['pictures/empty.svg: words in a picture for all languages']);
  expect(check(['shell/empty.svg'])).toEqual(['shell/empty.svg: outside pictures/']);
  expect(check(['pictures/welcome.it.png'])).toEqual(['pictures/welcome.it.png: no English key with a known language']);
});

test('no two entries of the menu have the same name', () => {
  for (const locale of LOCALES) {
    const names = Object.values(read(locale).nav ?? {});
    expect(names).not.toEqual([]);
    expect(names.filter((name, at) => names.indexOf(name) !== at), locale).toEqual([]);
  }
});

test('every problem code of the server has a text', () => {
  const sources = ['src/ProteoFM.Api', 'src/ProteoFM.Modules'].flatMap((folder) =>
    readdirSync(join(root, folder), { recursive: true, encoding: 'utf8' })
      .filter((file) => file.endsWith('.cs') && !/(^|\/)(obj|bin|Migrations)\//.test(file))
      .map((file) => readFileSync(join(root, folder, file), 'utf8')));
  const patterns = [
    /RejectedException\([^,()]+,\s*"([a-z_.]+)"/g,
    /ApiProblem\.Create\([^,()]+,\s*"([a-z_.]+)"/g,
    /=> "((?:auth|request|server)\.[a-z_]+|rate_limited|not_found)"/g,
  ];
  const codes = new Set(sources.flatMap((text) =>
    patterns.flatMap((pattern) => [...text.matchAll(pattern)].map((match) => match[1] ?? ''))));

  expect(codes.size).toBeGreaterThan(15);
  expect(codes).toContain('version.conflict');
  expect([...codes].filter((code) => code !== notForPeople && !(code.replaceAll('.', '_') in en.problem))).toEqual([]);
});

test.each([
  ['the open choice', { open: 'es', saved: 'fr', browser: ['de'], organization: 'en' }, 'es'],
  ['the saved choice', { open: null, saved: 'fr', browser: ['de'], organization: 'en' }, 'fr'],
  ['the first supported language of the browser', { open: null, saved: null, browser: ['ja-JP', 'de-AT', 'fr'], organization: 'en' }, 'de'],
  ['the language of the organization', { open: null, saved: null, browser: ['pt'], organization: 'en' }, 'en'],
  ['Turkish', { open: null, saved: null, browser: [] }, 'tr'],
  ['no language outside the list', { open: 'constructor', saved: '../de', browser: ['xx'] }, 'tr'],
])('the order of the choice comes to %s', (_step, wishes, expected) => {
  expect(chooseLocale(wishes)).toBe(expected);
});

test('only the five languages are known', () => {
  expect(isLocale('tr')).toBe(true);
  expect(isLocale('constructor')).toBe(false);
});

test('texts come in the chosen language', async () => {
  const i18n = await startI18n('tr');

  expect(i18n.t('signIn.title')).toBe('Giriş yap');
  await i18n.changeLanguage('es');
  expect(i18n.t('signIn.title')).toBe('Iniciar sesión');
});
