import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import { LOCALES } from './index';

type Tree = { [key: string]: string | Tree };

const guides = join(import.meta.dirname, '../../../docs/user-guides');
const pagesOf = (locale: string) => readdirSync(join(guides, locale)).sort();
const guide = (locale: string, page: string) => readFileSync(join(guides, locale, page), 'utf8');
const cases = LOCALES.flatMap((locale) => pagesOf('en').map((page) => [locale, page] as const));
const texts = (tree: Tree): string[] =>
  Object.values(tree).flatMap((value) => (typeof value === 'string' ? [value] : texts(value)));
const catalogue = (locale: string) => {
  const tree = JSON.parse(readFileSync(join(import.meta.dirname, `locales/${locale}.json`), 'utf8')) as Tree;
  return new Set(texts(tree).map((text) => text.replaceAll(/\{\{\w+\}\}/g, '…').replaceAll(/\s+/g, ' ')));
};
const count = (text: string, pattern: RegExp) => (text.match(pattern) ?? []).length;

test.each(LOCALES)('the %s guide has the pages of the English one', (locale) => {
  expect(pagesOf(locale)).toEqual(pagesOf('en'));
});

test.each(cases)('the %s guide names labels and messages as the interface does: %s', (locale, page) => {
  const known = catalogue(locale);
  const labels = [...guide(locale, page).matchAll(/\*\*([^*]+)\*\*/g)].map((match) => match[1] ?? '');
  const messages = [...guide(locale, page).matchAll(/^\| "(.+?)" \|/gm)].map((match) => match[1] ?? '');

  expect(labels.length).toBeGreaterThan(0);
  expect(messages.length).toBeGreaterThan(0);
  expect([...labels, ...messages].filter((text) => !known.has(text.replaceAll(/\s+/g, ' ')))).toEqual([]);
});

test.each(cases)('the %s guide has the sections, steps and rows of the English one: %s', (locale, page) => {
  for (const pattern of [/^#+ /gm, /^\d+\. /gm, /^\| /gm, /\*\*[^*]+\*\*/g]) {
    expect(count(guide(locale, page), pattern)).toBe(count(guide('en', page), pattern));
  }
});
