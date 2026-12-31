// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { onIntegrations, OPEN_REVIEW, REVIEWS, SOLVED_REVIEW, STOCK_REVIEW } from '../../../test/integrations';
import { openApp } from '../../../test/openApp';
import { LARGE_SEAL, onParts, SMALL_SEAL } from '../../../test/parts';
import { account } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';

const PAGE = '/integrations/sku-reviews';
const ONE = `GET ${REVIEWS}/${OPEN_REVIEW.id}`;
const LIST = `GET ${REVIEWS}`;
const CHANGED = 'This number changed after you opened it. Your decision was not carried out. Look at the new state and decide again.';
const MAP = `POST ${REVIEWS}/${OPEN_REVIEW.id}/map`;
const DISMISS = `POST ${REVIEWS}/${OPEN_REVIEW.id}/dismiss`;
const RIGHTS = [{ permission: 'ManageIntegrations', facilityIds: null }, { permission: 'ViewStock', facilityIds: null }] as const;

const server = (more: Record<string, Handler | Reply> = {}, permissions: typeof RIGHTS[number][] = [...RIGHTS]) => (
  onIntegrations(onParts(new FakeApi({}))).on({ 'GET /me': account({ permissions }), ...more })
);

const openPage = async (api: FakeApi, path = PAGE) => {
  const app = await openApp(path, api);
  await screen.findByRole('heading', { level: 1, name: 'Part numbers' });
  return app;
};

const openReview = async (api: FakeApi, code = OPEN_REVIEW.outsideCode) => {
  const app = await openPage(api);
  await app.user.click(await screen.findByRole('button', { name: `Show ${code}` }));
  return { ...app, dialog: within(await screen.findByRole('dialog', { name: /^Number of an outside system/ })) };
};

const labelOf = ({ sku, name }: { sku: string; name: string }) => `${sku} · ${name}`;

test('each number has its reason in words and our number beside it', async () => {
  await openPage(server());
  const open = await rowOf(OPEN_REVIEW.outsideCode);
  expect(open.getByText('No part in use has this number here.')).toBeInTheDocument();
  expect(open.getByText('No part is chosen yet')).toBeInTheDocument();
  expect(open.getByText('The other system takes SEAL-2S for our number.')).toBeInTheDocument();
  expect((await rowOf(STOCK_REVIEW.outsideCode)).getByText('Stock came for a number that no price list names.')).toBeInTheDocument();
});

test('the way to the page leads to what waits, and the state stands in the address', async () => {
  const api = server();
  const { user, address } = await openPage(api, '/integrations/sku-reviews?state=Open');
  await rowOf(OPEN_REVIEW.outsideCode);
  expect(screen.queryByText(SOLVED_REVIEW.outsideCode)).toBeNull();
  expect(within(screen.getByRole('navigation', { name: 'Sections' })).getByRole('link', { name: 'Part numbers' }))
    .toHaveAttribute('href', '/integrations/sku-reviews?state=Open');
  await user.click(screen.getByRole('combobox', { name: 'State' }));
  await user.click(await screen.findByRole('option', { name: 'Solved by itself', hidden: true }));
  await waitFor(() => expect(address()).toBe(`${PAGE}?state=Resolved`));
  await rowOf(SOLVED_REVIEW.outsideCode);
});

test('without a number the page says so', async () => {
  await openPage(server(), `${PAGE}?state=Dismissed`);
  expect(await screen.findByRole('heading', { name: 'No number matches this state.' })).toBeInTheDocument();
});

test('a refusal of the server stands in words', async () => {
  await openPage(server({ [`GET ${REVIEWS}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('a part is found by search and linked, and the page says from when it counts', async () => {
  const api = server();
  const { user, dialog } = await openReview(api);
  expect(dialog.getByText(/^The link works from the next price list on/)).toBeInTheDocument();
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Part/ }), labelOf(SMALL_SEAL));
  await user.click(dialog.getByRole('button', { name: 'Link to this part' }));
  expect(await dialog.findByText('The decision was carried out.')).toBeInTheDocument();
  expect(dialog.getByText('Linked to a part')).toBeInTheDocument();
  expect(dialog.getByText(SMALL_SEAL.sku)).toBeInTheDocument();
  expect(api.sent(MAP)).toEqual([{ version: OPEN_REVIEW.version, partId: SMALL_SEAL.id }]);
});

test('without a part nothing is sent', async () => {
  const api = server();
  const { user, dialog } = await openReview(api);
  await user.click(dialog.getByRole('button', { name: 'Link to this part' }));
  await waitFor(() => expect(dialog.getByRole('combobox', { name: /^Part/ })).toBeInvalid());
  expect(api.sent(MAP)).toEqual([]);
});

test('a number that changed in the meantime shows its new state, and the person decides again', async () => {
  const changed = { ...OPEN_REVIEW, state: 'Dismissed', decidedAt: '2027-01-15T08:59:00Z', version: 5 } as const;
  let isFirst = true;
  const api = server({
    [LIST]: () => ({ items: [isFirst ? OPEN_REVIEW : changed], total: 1 }),
    [ONE]: () => changed,
    [MAP]: () => {
      if (isFirst) {
        isFirst = false;
        return problem(409, 'version.conflict');
      }

      return { ...changed, state: 'Mapped', partId: LARGE_SEAL.id, partSku: LARGE_SEAL.sku, partName: LARGE_SEAL.name, version: 6 };
    },
  });
  const { user, dialog } = await openReview(api);
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Part/ }), labelOf(SMALL_SEAL));
  await user.click(dialog.getByRole('button', { name: 'Link to this part' }));
  await expectAlert(CHANGED);
  expect(api.asked(ONE)).toHaveLength(1);
  expect(dialog.getByText('Not needed')).toBeInTheDocument();
  // The choice is gone and nothing was sent a second time.
  expect(dialog.queryByRole('button', { name: new RegExp(`^${SMALL_SEAL.sku}`) })).toBeNull();
  expect(api.sent(MAP)).toHaveLength(1);

  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Part/ }), labelOf(LARGE_SEAL));
  await user.click(dialog.getByRole('button', { name: 'Link to this part' }));
  expect(await dialog.findByText('Linked to a part')).toBeInTheDocument();
  expect(api.sent(MAP).at(-1)).toEqual({ version: 5, partId: LARGE_SEAL.id });
});

/** Links the open number to a part, which the server refuses because of a change in between. */
const linkTooLate = async (api: FakeApi) => {
  const opened = await openReview(api);
  await chooseEntry(opened.user, opened.dialog.getByRole('combobox', { name: /^Part/ }), labelOf(SMALL_SEAL));
  await opened.user.click(opened.dialog.getByRole('button', { name: 'Link to this part' }));
  return opened;
};

test('a number that still waits is read alone after a change, and the list shows it too', async () => {
  const reason = 'The price or the pack does not fit the part.';
  const api = server({
    [LIST]: () => ({ items: [OPEN_REVIEW], total: 1 }),
    [ONE]: () => ({ ...OPEN_REVIEW, reason: 'WrongPrice', version: 5 }),
    [MAP]: () => problem(409, 'version.conflict'),
  });
  const { dialog } = await linkTooLate(api);
  await expectAlert(CHANGED);
  expect(dialog.getByText(reason)).toBeInTheDocument();
  // Once in the dialog and once in the row behind it.
  await waitFor(() => expect(screen.getAllByText(reason)).toHaveLength(2));
  expect(api.asked(ONE)).toHaveLength(1);
  expect(api.asked(LIST)).toHaveLength(1);
});

test('a number that solved itself in the meantime offers nothing more, and the list is read again', async () => {
  const api = server({
    [ONE]: () => ({ ...OPEN_REVIEW, state: 'Resolved', version: 5 }),
    [MAP]: () => problem(409, 'version.conflict'),
  });
  const { dialog } = await linkTooLate(api);
  await expectAlert(CHANGED);
  expect(dialog.getByText('Solved by itself')).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Link to this part' })).toBeNull();
  expect(api.asked(LIST)).toHaveLength(2);
});

test('a number that is gone in the meantime is told, and the list is read again', async () => {
  let isGone = false;
  const api = server({
    [LIST]: () => (isGone ? { items: [], total: 0 } : { items: [OPEN_REVIEW], total: 1 }),
    [ONE]: () => problem(404, 'not_found'),
    [MAP]: () => {
      isGone = true;
      return problem(409, 'version.conflict');
    },
  });
  const { dialog } = await linkTooLate(api);
  await expectAlert('Someone else has changed this in the meantime.');
  expect(dialog.queryByText('The decision was carried out.')).toBeNull();
  expect(api.asked(ONE)).toHaveLength(1);
  expect(api.asked(LIST)).toHaveLength(2);
  expect(api.sent(MAP)).toHaveLength(1);
  await waitFor(() => expect(screen.queryByRole('button', { name: `Show ${OPEN_REVIEW.outsideCode}`, hidden: true })).toBeNull());
});

test('marking a number as not needed asks first', async () => {
  const api = server();
  const { user, dialog } = await openReview(api);
  await user.click(dialog.getByRole('button', { name: 'Mark as not needed' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Mark as not needed' }));
  expect(api.sent(DISMISS)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Mark as not needed' }));
  expect(await dialog.findByText('The decision was carried out.')).toBeInTheDocument();
  expect(api.sent(DISMISS)).toEqual([{ version: OPEN_REVIEW.version }]);
});

test('a number that solved itself offers nothing to do', async () => {
  const { dialog } = await openReview(server(), SOLVED_REVIEW.outsideCode);
  expect(dialog.getByText('The price or the pack does not fit the part.')).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Link to this part' })).toBeNull();
  expect(dialog.queryByRole('button', { name: 'Mark as not needed' })).toBeNull();
});

test('who may not see parts reads why no part can be chosen', async () => {
  const { dialog } = await openReview(server({}, [RIGHTS[0]]));
  expect(dialog.getByText('Choosing a part needs the right to see the stock.')).toBeInTheDocument();
  expect(dialog.queryByRole('combobox', { name: /^Part/ })).toBeNull();
  expect(dialog.getByRole('button', { name: 'Mark as not needed' })).toBeInTheDocument();
});
