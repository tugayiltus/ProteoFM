import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import { LOCALES } from './index';

type Tree = { [key: string]: string | Tree };

const root = join(import.meta.dirname, '../../..');
const guide = (locale: string) => readFileSync(join(root, `docs/user-guides/${locale}/getting-started.md`), 'utf8');
const texts = (tree: Tree): string[] =>
  Object.values(tree).flatMap((value) => (typeof value === 'string' ? [value] : texts(value)));
const catalogue = (locale: string) => {
  const tree = JSON.parse(readFileSync(join(import.meta.dirname, `locales/${locale}.json`), 'utf8')) as Tree;
  return new Set(texts(tree).map((text) => text.replaceAll(/\{\{\w+\}\}/g, '…')));
};
const count = (text: string, pattern: RegExp) => (text.match(pattern) ?? []).length;

test.each(LOCALES)('the %s guide names labels and messages as the interface does', (locale) => {
  const known = catalogue(locale);
  const labels = [...guide(locale).matchAll(/\*\*([^*]+)\*\*/g)].map((match) => match[1] ?? '');
  const messages = [...guide(locale).matchAll(/^\| "(.+?)" \|/gm)].map((match) => match[1] ?? '');

  expect(labels.length).toBeGreaterThan(0);
  expect(messages.length).toBeGreaterThan(0);
  expect([...labels, ...messages].filter((text) => !known.has(text.replaceAll(/\s+/g, ' ')))).toEqual([]);
});

test.each(LOCALES)('the %s guide has the sections, steps and rows of the English one', (locale) => {
  for (const pattern of [/^#+ /gm, /^\d+\. /gm, /^\| /gm, /\*\*[^*]+\*\*/g]) {
    expect(count(guide(locale), pattern)).toBe(count(guide('en'), pattern));
  }
});
