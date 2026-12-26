import { randomUUID } from 'node:crypto';
import { expect } from '@playwright/test';
import { sessionFile, test } from './installation';
import { change, made } from './people';

// Together a little less than the million characters that a definition can have, in letters of three bytes.
const FIELDS = 235;
const LONGEST_INSTRUCTIONS = 4000;

// A little more than the limits of the gateway, so that all of it is on its way when the refusal comes.
const TOO_LARGE_FOR_A_DRAFT = 3_300_000;
const TOO_LARGE_ELSEWHERE = 1_100_000;

const largeSection = () => ({
  id: randomUUID(),
  title: 'Filter',
  fields: Array.from({ length: FIELDS }, () => ({
    type: 'text', id: randomUUID(), phase: 'Work', label: 'Remarks', instructions: '한'.repeat(LONGEST_INSTRUCTIONS),
  })),
});

test('the gateway lets the largest draft of a procedure through, and only there', async ({ browser }, { project }) => {
  const context = await browser.newContext({ storageState: sessionFile(project.name) });
  const { request } = context;
  const { organization: { id } } = await (await request.get('/api/v1/me')).json() as { organization: { id: string } };
  const base = `/api/v1/orgs/${id}/procedures`;
  const procedure = await made<{ id: string; version: number }>(request, 'POST', base, { code: 'LARGE', title: 'Large' });

  const draft = await made<{ faults: unknown[] }>(
    request, 'PUT', `${base}/${procedure.id}/draft`, { version: procedure.version, definition: { sections: [largeSection()] } });
  const tooLarge = await change(
    request, 'PUT', `${base}/${procedure.id}/draft`, { version: 2, padding: 'a'.repeat(TOO_LARGE_FOR_A_DRAFT) });
  const elsewhere = await change(
    request, 'PUT', `${base}/${procedure.id}`, { version: 2, padding: 'a'.repeat(TOO_LARGE_ELSEWHERE) });

  expect(draft.faults).toEqual([]);
  expect([tooLarge.status(), elsewhere.status()]).toEqual([413, 413]);
  await context.close();
});
