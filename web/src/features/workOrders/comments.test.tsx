// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { CAN, COMMENTS, ECE, JOB, sideRoutes } from '../../../test/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const LIST = `GET ${ONE}/comments`;
const SEND = `POST ${ONE}/comments`;
const CANDIDATES = `GET ${ONE}/mention-candidates`;
const UNCONFIRMED = /^It is not certain that this comment was saved/;
const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};

/** Somebody who only sees the work. Comments need no other right. */
const job = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
  [`GET ${ONE}`]: () => JOB,
  [`GET ${ONE}/history`]: () => items([]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  ...sideRoutes(ONE),
  [CANDIDATES]: () => items([CAN, ECE]),
  ...more,
});

const keysOf = (server: FakeApi) => (
  server.calls.filter((call) => call.route === SEND).map(({ headers }) => headers.get('Idempotency-Key'))
);

async function openDialog(user: UserEvent, opener = 'Write a comment') {
  await user.click(await screen.findByRole('button', { name: opener }));
  return within(await screen.findByRole('dialog', { name: 'Write a comment' }));
}

const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test('the comments show who wrote what, and whom it was meant for', async () => {
  await openApp(`/work-orders/${JOB.id}`, job());
  const [latest, first] = within(await screen.findByRole('list', { name: 'Comments' })).getAllByRole('listitem');
  expect(latest).toHaveTextContent('Can Demir');
  expect(latest).toHaveTextContent(/I bring it at noon\./);
  expect(latest).toHaveTextContent('Mentioned: Ece Arslan');
  expect(first).toHaveTextContent('Former member');
  expect(first).not.toHaveTextContent('Mentioned');
});

test('without comments the page says so, and also the page of the technician has them', async () => {
  await openApp(`/field/my-jobs/${JOB.id}`, job({ [LIST]: () => items([]) }));
  expect(await screen.findByText('No comments yet')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Write a comment' })).toBeInTheDocument();
});

test('comments that cannot be read are an error and not an empty list', async () => {
  await openApp(`/work-orders/${JOB.id}`, job({ [LIST]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByText('No comments yet')).not.toBeInTheDocument();
});

test('older comments stand on the next page', async () => {
  const server = job({ [LIST]: () => ({ items: COMMENTS, total: 60 }) });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const pages = within(await screen.findByRole('navigation', { name: 'Pages of the comments' }));
  await user.click(pages.getByRole('button', { name: /next/i }));
  await waitFor(() => expect(new URLSearchParams(server.asked(LIST).at(-1)).get('page')).toBe('2'));
});

test('a comment tells the people whom it mentions', async () => {
  const server = job({ [SEND]: () => COMMENTS[0] });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const dialog = await openDialog(user);
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(server.sent(SEND)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Comment/ }), ' The filter is here. ');
  await user.type(dialog.getByRole('searchbox'), 'Ece');
  await waitFor(() => expect(new URLSearchParams(server.asked(CANDIDATES).at(-1)).get('search')).toBe('Ece'));
  await user.click(await dialog.findByRole('button', { name: `Add ${ECE.name}` }));
  const listsBefore = server.asked(LIST).length;
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  await expectClosed();
  expect(server.sent(SEND)).toEqual([{ text: 'The filter is here.', mentions: [ECE.id] }]);
  await waitFor(() => expect(server.asked(LIST).length).toBeGreaterThan(listsBefore));
});

test('a refused person can be taken out of the comment', async () => {
  const server = job({ [SEND]: () => problem(422, 'comment.wrong_mention') });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const dialog = await openDialog(user);
  await user.type(dialog.getByRole('textbox', { name: /^Comment/ }), 'Please look');
  await user.click(await dialog.findByRole('button', { name: `Add ${CAN.name}` }));
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  await expectAlert('see');
  expect(dialog.queryByText(UNCONFIRMED)).not.toBeInTheDocument();

  server.on({ [SEND]: () => COMMENTS[0] });
  const [remove] = dialog.getAllByRole('button', { name: `Remove ${CAN.name}` });
  if (remove) {
    await user.click(remove);
  }

  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  await expectClosed();
  expect(server.sent(SEND)[1]).toEqual({ text: 'Please look', mentions: [] });
});

test('a comment without an answer outlives its dialog and is sent again as it was', async () => {
  const server = job({ [SEND]: lost });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const dialog = await openDialog(user);
  await user.type(dialog.getByRole('textbox', { name: /^Comment/ }), 'The pump is loud');
  await user.click(await dialog.findByRole('button', { name: `Add ${CAN.name}` }));
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  expect(await dialog.findByText(UNCONFIRMED)).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^Comment/ })).toHaveAttribute('readonly');
  expect(dialog.getByText('Mentioned: Can Demir')).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Cancel' }));
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Close without saving?' })).getByRole('button', { name: 'Close without saving' }));
  await expectClosed();
  expect(screen.getByText(UNCONFIRMED)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Write a comment' })).not.toBeInTheDocument();

  const again = await openDialog(user, 'Send it again');
  server.on({ [SEND]: () => COMMENTS[0] });
  await user.click(again.getByRole('button', { name: 'Send it again' }));
  await expectClosed();
  expect(screen.queryByText(UNCONFIRMED)).not.toBeInTheDocument();
  const [first, second] = server.sent(SEND);
  expect(second).toEqual(first);
  expect(new Set(keysOf(server)).size).toBe(1);
});

test('another comment after a lost answer is a new request', async () => {
  const server = job({ [SEND]: lost });
  const { user } = await openApp(`/work-orders/${JOB.id}`, server);
  const dialog = await openDialog(user);
  await user.type(dialog.getByRole('textbox', { name: /^Comment/ }), 'First');
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  await dialog.findByText(UNCONFIRMED);
  await user.click(dialog.getByRole('button', { name: 'Write another comment' }));
  // The button is gone, so the focus moves on to the text.
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Comment/ })).toHaveFocus());
  server.on({ [SEND]: () => COMMENTS[0] });
  await user.keyboard(' and second');
  await user.click(dialog.getByRole('button', { name: 'Send the comment' }));
  await expectClosed();
  const [first, second] = keysOf(server);
  expect(second).not.toBe(first);
});
