// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { CHOSEN, LEAK_DRAFT, onSuggestion, PREVIEW, REFUSED_DRAFT, SUGGESTIONS, TWIN } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { groupOf } from '../../../test/queries';
import { WATER, WORK_TYPES } from '../../../test/workCatalog';
import type { SuggestionItem } from './suggestions';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${SUGGESTIONS}/${LEAK_DRAFT.id}`;
const PAGE = `/suggestions/${LEAK_DRAFT.id}`;
const FINDING_ID = '0199b3a0-0000-7000-8000-0000000f5021';

const planner = (suggestion: SuggestionItem = LEAK_DRAFT, more: Record<string, Handler | Reply> = {}) => onSuggestion(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }, { permission: 'ViewAssets', facilityIds: null }] }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [`GET ${ORG}/departments`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
}), suggestion).on(more);

test('the page says that a machine wrote the draft, where every field comes from and how sure it is', async () => {
  await openApp(PAGE, planner());
  await screen.findByRole('heading', { level: 1, name: 'Seal of the booster pump leaks' });
  expect(screen.getByText('A machine drafted this')).toBeTruthy();
  expect(screen.getByText('It can be wrong. Check every field before you decide.')).toBeTruthy();
  expect(screen.getByText('The booster pump leaks oil at the seal.')).toBeTruthy();
  expect(screen.getAllByText('From the machine').length).toBeGreaterThan(1);
  expect(screen.getAllByText('From the source')).toHaveLength(1);
  expect(screen.getAllByText('From a person')).toHaveLength(1);
  expect(screen.getAllByText('Uncertain, check it').length).toBeGreaterThan(0);
  expect(screen.getAllByText(/40% sure/).length).toBeGreaterThan(0);
});

test('symptom, suggested class, grounds and confirmed cause stand apart, and the cause cannot be filled in', async () => {
  await openApp(PAGE, planner());
  const fault = await groupOf('The fault');
  for (const label of ['Symptom', 'Suggested class', 'Confirmed cause']) {
    expect(fault.getByText(label)).toBeTruthy();
  }
  expect(fault.getByText('Not known yet. The person who does the work confirms the cause there.')).toBeTruthy();
  expect(fault.getAllByText('Used by the machine')).toHaveLength(1);
  expect(fault.getByRole('link', { name: 'PR-4 Replace a seal' })).toBeTruthy();
  expect(fault.queryByRole('textbox')).toBeNull();
});

test('two assets of the same name need a choice, and nothing is chosen beforehand', async () => {
  let current = LEAK_DRAFT;
  const server = planner(LEAK_DRAFT, {
    [`GET ${ONE}`]: () => current,
    [`PUT ${ONE}`]: () => {
      current = CHOSEN;
      return current;
    },
  });
  const app = await openApp(PAGE, server);
  const choice = await groupOf('Which asset is it?');
  for (const option of choice.getAllByRole('radio')) {
    expect((option as HTMLInputElement).checked).toBe(false);
  }
  expect(choice.getByRole('radio', { name: new RegExp(`^${BOOSTER.code} `) })).toBeTruthy();
  await app.user.click(choice.getByRole('radio', { name: new RegExp(`^${TWIN.code} `) }));
  await app.user.click(choice.getByRole('button', { name: 'Save this choice' }));
  // The place of the first pump does not go along with the other one.
  await waitFor(() => expect(server.sent(`PUT ${ONE}`)).toEqual([
    expect.objectContaining({ version: 4, assetId: TWIN.id, locationId: null, isAssetDecided: true, title: 'Seal of the booster pump leaks' }),
  ]));
  expect(await choice.findByText('These assets fit the words. Choose another one if this one is wrong.')).toBeTruthy();
});

test('when picture and words name different assets, the page asks which one is right, also with an asset filled in', async () => {
  const [booster] = LEAK_DRAFT.assets;
  if (!booster) {
    throw new Error('The draft has no asset.');
  }

  // The words named the booster pump and it stands in the field already. Only the picture says something else.
  const seen: SuggestionItem = {
    ...LEAK_DRAFT, source: { ...LEAK_DRAFT.source, kind: 'Picture' }, assets: [{ ...booster, confidence: 1 }],
  };
  let current = seen;
  const server = planner(seen, {
    [`GET ${ONE}`]: () => current,
    [`PUT ${ONE}`]: () => {
      current = { ...seen, isAssetDecided: true, needsChoice: false, version: 5 };
      return current;
    },
  });
  const app = await openApp(PAGE, server);
  const choice = await groupOf('Which asset is it?');
  const reported = choice.getByRole('radio', { name: new RegExp(`^${BOOSTER.code} `) });
  expect((reported as HTMLInputElement).checked).toBe(false);
  expect(screen.getByRole('button', { name: 'Approve and make the work' }).getAttribute('aria-disabled')).toBe('true');

  await app.user.click(reported);
  await app.user.click(choice.getByRole('button', { name: 'Save this choice' }));
  await waitFor(() => expect(server.sent(`PUT ${ONE}`)).toEqual([
    expect.objectContaining({ version: 4, assetId: BOOSTER.id, locationId: BUILDING.id, isAssetDecided: true }),
  ]));
  await waitFor(() => expect(screen.getByRole('button', { name: 'Approve and make the work' }).getAttribute('aria-disabled')).toBeNull());
});

test('the preview tells the time of the site, also to a person in another time zone', async () => {
  const person = account({ permissions: [{ permission: 'ManageWorkOrders', facilityIds: null }, { permission: 'ViewAssets', facilityIds: null }] });
  await openApp(PAGE, planner(LEAK_DRAFT, { 'GET /me': { ...person, user: { ...person.user, timeZone: 'America/New_York' } } }));
  const preview = await groupOf('What would happen');
  expect(await preview.findByText(/Dec 31, 2026, 10:00/)).toBeTruthy();
});

test('the preview names team, start and expected end, or why there is no proposal', async () => {
  const app = await openApp(PAGE, planner());
  const preview = await groupOf('What would happen');
  expect(await preview.findByText('Night shift')).toBeTruthy();
  expect(preview.getByText('Possible start')).toBeTruthy();
  expect(preview.getByText('Expected end')).toBeTruthy();
  expect(preview.getByText('A look ahead. Nobody is assigned and no time is booked.')).toBeTruthy();
  app.unmount();

  await openApp(PAGE, planner(LEAK_DRAFT, {
    [`GET ${ONE}/preview`]: () => ({ ...PREVIEW, startsAt: null, endsAt: null, refusal: 'schedule.no_time' }),
  }));
  expect(await screen.findByText(/Nobody who fits has enough free time in the next two weeks\./)).toBeTruthy();
});

test('a draft that failed, was off or was held back is filled in by hand', async () => {
  for (const [draft, words] of [
    ['Failed', 'The machine could not draft this'], ['Off', 'The machine help is off'],
    ['Withheld', 'Nothing was sent to the machine, because the content is sensitive'],
  ] as const) {
    const app = await openApp(PAGE, planner({ ...LEAK_DRAFT, draft }));
    expect(await screen.findByText(words)).toBeTruthy();
    expect(screen.getByText('Fill in the fields yourself. The source stays below.')).toBeTruthy();
    app.unmount();
  }
});

test('a finding that changed since the draft says so and leads to it', async () => {
  await openApp(PAGE, planner({ ...LEAK_DRAFT, source: { ...LEAK_DRAFT.source, kind: 'Finding', id: FINDING_ID, isCurrent: false } }));
  expect(await screen.findByText('The source has changed since this draft')).toBeTruthy();
  expect(screen.getByRole('link', { name: 'Open the finding' }).getAttribute('href')).toBe(`/findings/${FINDING_ID}`);
});

test('a person corrects a field, and the others go back as they were', async () => {
  const server = planner(CHOSEN, { [`PUT ${ONE}`]: () => CHOSEN });
  const app = await openApp(`${PAGE}/edit`, server);
  const title = await screen.findByRole('textbox', { name: /^Subject/ });
  await app.user.clear(title);
  await app.user.type(title, 'Replace the seal');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(app.address()).toBe(PAGE));
  expect(server.sent(`PUT ${ONE}`)).toEqual([expect.objectContaining({
    version: 5, title: 'Replace the seal', priority: 'High', assetId: BOOSTER.id, estimateMinutes: 45, dueAt: null, isAssetDecided: true,
  })]);
  expect(screen.queryByRole('textbox', { name: /cause/i })).toBeNull();
});

test('a correction that comes too late keeps the words and offers the new state', async () => {
  const app = await openApp(`${PAGE}/edit`, planner(CHOSEN, { [`PUT ${ONE}`]: problem(409, 'version.conflict') }));
  const title = await screen.findByRole('textbox', { name: /^Subject/ });
  await app.user.type(title, ' badly');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await app.user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Load the current version?' }));
  await app.user.click(question.getByRole('button', { name: 'Replace and load' }));
  await waitFor(() => expect(screen.getByRole<HTMLInputElement>('textbox', { name: /^Subject/ }).value).toBe('Seal of the booster pump leaks'));
});

test('a decided suggestion cannot be corrected, and a missing one says so', async () => {
  const app = await openApp(`/suggestions/${REFUSED_DRAFT.id}/edit`, planner(REFUSED_DRAFT));
  expect(await screen.findByText('This suggestion has been decided and cannot be changed any more.')).toBeTruthy();
  expect(screen.queryByRole('button', { name: 'Save' })).toBeNull();
  app.unmount();

  await openApp(PAGE, planner(LEAK_DRAFT, { [`GET ${ONE}`]: problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});
