import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import en from './locales/en.json';
import { LOCALES, chooseLocale, isLocale, startI18n } from './index';

type Tree = { [key: string]: string | Tree };

// Only the server of an identity provider gets this one.
const notForPeople = 'auth.logout_token_invalid';

const root = join(import.meta.dirname, '../../..');
const read = (locale: string) =>
  JSON.parse(readFileSync(join(import.meta.dirname, `locales/${locale}.json`), 'utf8')) as Tree;
const flatten = (tree: Tree, prefix = ''): [string, string][] => Object.entries(tree).flatMap(([key, value]) =>
  typeof value === 'string' ? [[prefix + key, value] as [string, string]] : flatten(value, `${prefix}${key}.`));
const placeholders = (text: string) => (text.match(/\{\{\w+\}\}|<\/?\d+>/g) ?? []).sort();
const pluralForm = /_(zero|one|two|few|many|other)$/;

test.each(LOCALES)('%s has every text of the English catalogue, with the same placeholders', (locale) => {
  const english = new Map(flatten(en));
  const texts = new Map(flatten(read(locale)));
  const names = (catalogue: Map<string, string>) => [...new Set([...catalogue.keys()].map((key) => key.replace(pluralForm, '')))].sort();

  expect(names(texts)).toEqual(names(english));
  for (const [key, text] of texts) {
    expect(text.trim(), key).not.toBe('');
    expect(text, key).toBe(text.normalize('NFC'));
    const original = english.get(key) ?? english.get(key.replace(pluralForm, '_other')) ?? '';
    expect(placeholders(text), key).toEqual(placeholders(original));
  }
});

test.each(LOCALES)('%s has the plural forms that the language needs', (locale) => {
  const keys = flatten(read(locale)).map(([key]) => key);
  const plurals = new Set(keys.filter((key) => pluralForm.test(key)).map((key) => key.replace(pluralForm, '')));

  for (const name of plurals) {
    for (const form of new Intl.PluralRules(locale).resolvedOptions().pluralCategories) {
      expect(keys).toContain(`${name}_${form}`);
    }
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
