import { join } from 'node:path';
import { ESLint } from 'eslint';
import { expect, test } from 'vitest';

const WEB = join(import.meta.dirname, '..');
// The rules need the types, so the samples take the place of a file that exists.
const PAGE = join(WEB, 'src/shell/Page.tsx');
const NAME = '@typescript-eslint/naming-convention';
const TEXT = 'no-restricted-syntax';

/** The rules of names and texts that a piece of code breaks. */
async function broken(code: string) {
  const [result] = await new ESLint({ cwd: WEB }).lintText(code, { filePath: PAGE });
  return result?.messages.map(({ ruleId }) => ruleId).filter((rule) => rule === NAME || rule === TEXT);
}

test('names have the style of their kind', { timeout: 60_000 }, async () => {
  expect(await broken('export const work_order = 1;\n')).toEqual([NAME]);
  expect(await broken('export type workOrder = string;\n')).toEqual([NAME]);
  expect(await broken('export function Load_page() { return 1; }\n')).toEqual([NAME]);
  expect(await broken('export const workOrder = 1;\nexport const PAGE_SIZE = 25;\nexport type WorkOrder = string;\n')).toEqual([]);
});

test('a component holds no text of its own', { timeout: 60_000 }, async () => {
  const component = (content: string) => `export function Sample({ isOpen }: { isOpen: boolean }) {\n  return ${content};\n}\n`;
  expect(await broken(component('<p>{isOpen}Save</p>'))).toEqual([TEXT]);
  expect(await broken(component("<p>{'Save'}{isOpen}</p>"))).toEqual([TEXT]);
  expect(await broken(component("<p>{isOpen ? 'Open' : ''}</p>"))).toEqual([TEXT]);
  expect(await broken(component('<img alt="Pump" hidden={isOpen} />'))).toEqual([TEXT]);
  expect(await broken(component("<p title={isOpen ? 'Open' : 'Closed'} />"))).toEqual([TEXT, TEXT]);
  expect(await broken(component('<p className="wide" hidden={isOpen}>{1} · –</p>'))).toEqual([]);
});
