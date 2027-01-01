import { readFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';

const source = join(import.meta.dirname, '..');
const LIST = /<MetadataList(?=[\s>])[^>]*>/g;
const withoutLabelWidth = (code: string) => (code.match(LIST) ?? []).filter((list) => !/\slabel=/.test(list));

test('every list says how much room its labels take, so that they leave some for the values', () => {
  const files = readdirSync(source, { recursive: true, encoding: 'utf8' }).filter((file) => file.endsWith('.tsx'));
  const lists = files.map((file) => ({ file, code: readFileSync(join(source, file), 'utf8') }));
  expect(lists.filter(({ code }) => code.match(LIST))).not.toHaveLength(0);
  expect(lists.filter(({ code }) => withoutLabelWidth(code).length > 0).map(({ file }) => file)).toEqual([]);
});

test('the check finds a list that says nothing about its labels', () => {
  expect(withoutLabelWidth('<MetadataList><MetadataListItem label="Name">')).toEqual(['<MetadataList>']);
  expect(withoutLabelWidth('<MetadataList\n  title="Preview"\n>')).toHaveLength(1);
  expect(withoutLabelWidth('<MetadataList label={HALF_FOR_LABELS}>')).toEqual([]);
});
