import { existsSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import { LOCALES } from '../i18n';
import { PRODUCT_NAME } from './brand';

interface Brand {
  name: string;
  owner: string;
  repository: string;
  descriptions: Record<string, string>;
  approvedAssets: string[];
}

const root = join(import.meta.dirname, '../../..');
const read = (path: string) => readFileSync(join(root, path), 'utf8');
const brand = JSON.parse(read('branding/brand.json')) as Brand;

test('the manifest is complete', () => {
  expect(brand.owner).not.toBe('');
  expect(brand.repository).toMatch(/^https:\/\/github\.com\/[\w-]+\/[\w-]+$/);
  expect(Object.keys(brand.descriptions).sort()).toEqual([...LOCALES].sort());
  expect(Object.values(brand.descriptions)).not.toContain('');
  expect(brand.approvedAssets.filter((path) => !existsSync(join(root, path)))).toEqual([]);
});

test('the web app and the server use the name of the manifest', () => {
  expect(PRODUCT_NAME).toBe(brand.name);
  expect(read('web/index.html')).toContain(`<title>${brand.name}</title>`);
  expect(read('src/ProteoFM.Modules/Brand.cs')).toContain(`Name = "${brand.name}"`);
});

test('every mail names the product', () => {
  const mails = JSON.parse(read('src/ProteoFM.Modules/Mail/account-mails.json')) as Record<
    string, Record<string, { body: string }>>;
  const bodies = Object.values(mails).flatMap((texts) => Object.values(texts).map((mail) => mail.body));
  expect(bodies).not.toHaveLength(0);
  expect(bodies.filter((body) => !body.includes(brand.name))).toEqual([]);
});
