// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import {
  COMING_MANUAL, ENDED_MANUAL, LEAVING_MANUAL, MANUAL_ROWS, MANUALS, onManuals, SECOND_EDITION, THIRD_EDITION, WITHDRAWN_MANUAL,
} from '../../../test/manuals';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';
import { NEW_ROUND, PUMP_ROUND } from '../../../test/procedures';
import { listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';
import { manualLabel } from './manuals';

const NOT_CERTAIN = /^It is not certain that this was saved/;
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const WRITER = may('ViewAssets', 'ManageCategories');
const READER = may('ViewAssets');
const server = (more: Record<string, Handler | Reply> = {}) => onManuals(new FakeApi({ 'GET /me': WRITER })).on(more);
const queryOf = (api: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));
const keysOf = (api: FakeApi, route: string) => (
  api.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'))
);
const lost = () => {
  throw new TypeError('The connection is lost');
};

async function openDialog(user: UserEvent, name: string) {
  await user.click(await screen.findByRole('button', { name }));
  return within(await screen.findByRole('dialog', { name }));
}
const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
const third = `${MANUALS}/${THIRD_EDITION.id}`;

test('the list says in words what holds for each edition', async () => {
  await openApp('/manuals', server());

  expect(await screen.findByRole('heading', { level: 1, name: 'Manuals' })).toBeInTheDocument();
  const newest = await rowOf(manualLabel(THIRD_EDITION));
  expect(newest.getByRole('link', { name: 'NW 40 service manual (3)' })).toHaveAttribute('href', `/manuals/${THIRD_EDITION.id}`);
  expect(newest.getByText('Nordwell NW 40')).toBeInTheDocument();
  expect(newest.getByText('In force')).toBeInTheDocument();
  expect(newest.getByText('Oct 1, 2026')).toBeInTheDocument();
  expect((await rowOf(manualLabel(SECOND_EDITION))).getByText('Replaced by a newer edition')).toBeInTheDocument();
  expect((await rowOf(manualLabel(WITHDRAWN_MANUAL))).getByText('Withdrawn')).toBeInTheDocument();
  expect((await rowOf(manualLabel(COMING_MANUAL))).getByText('Not in force yet')).toBeInTheDocument();
  expect((await rowOf(manualLabel(ENDED_MANUAL))).getByText('Ended')).toBeInTheDocument();
  expect((await rowOf(manualLabel(LEAVING_MANUAL))).getByText('In force until the next edition')).toBeInTheDocument();
});

test('the search and the filter go to the server and stay in the address', async () => {
  const api = server();
  const { user, address } = await openApp('/manuals', api);
  await rowOf(manualLabel(THIRD_EDITION));

  const state = screen.getByRole('combobox', { name: /^State/ });
  await user.click(state);
  await user.click(await listOf(state).findByRole('option', { name: 'In force', hidden: true }));
  await user.type(screen.getByLabelText('Search by title, brand or model'), 'pump');

  await waitFor(() => expect(queryOf(api, `GET ${MANUALS}`)).toEqual({ search: 'pump', isInForce: 'true', page: '1', pageSize: '25' }));
  expect(address()).toBe('/manuals?state=active&search=pump');
});

test('an empty list says so', async () => {
  await openApp('/manuals?search=nothing', server({ [`GET ${MANUALS}`]: { items: [], total: 0 } }));

  expect(await screen.findByRole('heading', { level: 2, name: 'No manual matches.' })).toBeInTheDocument();
});

test('a manual shows its days, its file, its editions and the procedures with its steps', async () => {
  await openApp(`/manuals/${SECOND_EDITION.id}`, server());

  expect(await screen.findByRole('heading', { level: 1, name: SECOND_EDITION.title })).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'The next edition' })).toHaveAttribute('href', `/manuals/${THIRD_EDITION.id}`);
  expect(screen.getAllByRole('link', { name: 'second.pdf' })[0]).toHaveAttribute('href', expect.stringMatching(/\/content$/) as string);
  // Only the newest edition can have a next one.
  expect(screen.queryByRole('button', { name: 'Next edition' })).not.toBeInTheDocument();

  const editions = within(await screen.findByRole('table', { name: 'Editions' }));
  expect(editions.getAllByRole('link', { name: /service manual/ })).toHaveLength(2);

  const procedures = within(await screen.findByRole('table', { name: 'Procedures with steps from this manual' }));
  expect(procedures.getByRole('link', { name: 'PMP-1 Pump round' })).toHaveAttribute('href', `/procedures/${PUMP_ROUND.id}/edit`);
  expect(procedures.getByText('Review open')).toBeInTheDocument();
  expect(procedures.getByRole('link', { name: 'PMP-2 Pump round' })).toHaveAttribute('href', `/procedures/${NEW_ROUND.id}`);
});

test('a withdrawn manual says when and why, and takes no file any more', async () => {
  await openApp(`/manuals/${WITHDRAWN_MANUAL.id}`, server());

  expect(await screen.findByText(/^Withdrawn: Dec 20, 2026/)).toBeInTheDocument();
  expect(screen.getByText('Reason: The torque values are wrong.')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Withdraw' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Upload' })).not.toBeInTheDocument();
  // After a wrong file the next edition is the way on.
  expect(screen.getByRole('button', { name: 'Next edition' })).toBeInTheDocument();
});

test('a new manual is written once and opens', async () => {
  const created = { ...COMING_MANUAL, id: THIRD_EDITION.id };
  const api = server({
    [`POST ${MANUALS}`]: () => Response.json(created, { status: 201 }),
    [`GET ${third}`]: created,
  });
  const { user, address } = await openApp('/manuals', api);
  const dialog = await openDialog(user, 'New manual');

  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(dialog.getByRole('textbox', { name: /^Title/ })).toBeInvalid();
  expect(api.sent(`POST ${MANUALS}`)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Title/ }), ' Fan guide ');
  await user.type(dialog.getByRole('textbox', { name: /^Brand/ }), 'Nordwell');
  await user.type(dialog.getByRole('textbox', { name: /^Model/ }), 'F 9');
  await user.type(dialog.getByRole('textbox', { name: /^Edition/ }), '1');
  await user.type(dialog.getByLabelText(/^In force from/), '2099-01-01{Enter}');
  await user.type(dialog.getByRole('spinbutton', { name: /^Pages/ }), '48');
  await user.tab();
  await user.click(dialog.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(address()).toBe(`/manuals/${THIRD_EDITION.id}`));
  expect(api.sent(`POST ${MANUALS}`)).toEqual([{
    title: 'Fan guide', manufacturer: 'Nordwell', model: 'F 9', edition: '1', startsOn: '2099-01-01', endsOn: null, pageCount: 48,
  }]);
  expect(await screen.findByRole('heading', { level: 1, name: 'Fan guide' })).toBeInTheDocument();
});

test('the next edition keeps the title, and an edition that is taken stays in the form', async () => {
  let isTaken = true;
  const api = server({
    [`POST ${third}/editions`]: () => {
      if (isTaken) {
        isTaken = false;
        return problem(409, 'manual.edition_taken');
      }

      return Response.json(COMING_MANUAL, { status: 201 });
    },
  });
  const { user, address } = await openApp(`/manuals/${THIRD_EDITION.id}`, api);
  const dialog = await openDialog(user, 'Next edition');
  expect(dialog.getByRole('textbox', { name: /^Title/ })).toHaveValue(THIRD_EDITION.title);
  // The manual keeps its brand and its model.
  expect(dialog.queryByRole('textbox', { name: /^Model/ })).not.toBeInTheDocument();

  await user.type(dialog.getByRole('textbox', { name: /^Edition/ }), '3');
  await user.type(dialog.getByLabelText(/^In force from/), '2099-01-01{Enter}');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('This manual already has this edition.');

  await user.type(dialog.getByRole('textbox', { name: /^Edition/ }), 'a');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(`/manuals/${COMING_MANUAL.id}`));
  expect(api.sent(`POST ${third}/editions`).at(-1)).toEqual({
    version: THIRD_EDITION.version, title: THIRD_EDITION.title, edition: '3a', startsOn: '2099-01-01', endsOn: null, pageCount: null,
  });
});

test('a withdrawal needs a reason, counts once and shows at once', async () => {
  let current = THIRD_EDITION;
  let isLost = true;
  const api = server({
    [`GET ${third}`]: () => current,
    [`POST ${third}/withdraw`]: () => {
      if (isLost) {
        isLost = false;
        return lost();
      }

      current = { ...THIRD_EDITION, isInForce: false, withdrawnAt: '2026-12-30T09:00:00Z', withdrawalReason: 'Wrong file' };
      return current;
    },
  });
  const { user } = await openApp(`/manuals/${THIRD_EDITION.id}`, api);
  const dialog = await openDialog(user, 'Withdraw');

  await user.click(dialog.getByRole('button', { name: 'Withdraw' }));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid();

  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Wrong file');
  await user.click(dialog.getByRole('button', { name: 'Withdraw' }));
  expect(await dialog.findByText(NOT_CERTAIN)).toBeInTheDocument();

  await user.click(dialog.getByRole('button', { name: 'Withdraw' }));
  await expectClosed();
  expect(await screen.findByText('Reason: Wrong file')).toBeInTheDocument();
  const route = `POST ${third}/withdraw`;
  expect(api.sent(route)).toEqual([{ version: 4, reason: 'Wrong file' }, { version: 4, reason: 'Wrong file' }]);
  expect(new Set(keysOf(api, route)).size).toBe(1);
  // The button of the dialog is gone, so the focus goes to what stands beside it.
  await waitFor(() => expect(screen.getByRole('link', { name: 'All manuals' })).toHaveFocus());
});

test('the file of an edition is sent once and shows that it is being checked', async () => {
  let current = COMING_MANUAL;
  const one = `${MANUALS}/${COMING_MANUAL.id}`;
  const api = server({
    [`GET ${one}`]: () => current,
    [`POST ${one}/files`]: () => {
      current = { ...COMING_MANUAL, file: ENDED_MANUAL.file };
      return Response.json(current.file, { status: 201 });
    },
  });
  const { user } = await openApp(`/manuals/${COMING_MANUAL.id}`, api);

  const input = await screen.findByLabelText(/^PDF of the manual/, { selector: 'input[type=file]' });
  await user.upload(input, chosenFile('boiler.pdf', 'application/pdf'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));

  expect(await screen.findByText('The file is saved.')).toBeInTheDocument();
  expect(await screen.findByText('boiler.pdf')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'boiler.pdf' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Upload' })).not.toBeInTheDocument();
  expect(queryOf(api, `POST ${one}/files`)).toEqual({ name: 'boiler.pdf' });
});

test('a person who may only read assets sees the manuals and nothing to change', async () => {
  const api = server({ 'GET /me': READER });
  const { router } = await openApp('/manuals', api);
  await rowOf(manualLabel(THIRD_EDITION));
  expect(screen.queryByRole('button', { name: 'New manual' })).not.toBeInTheDocument();

  await router.navigate(`/manuals/${COMING_MANUAL.id}`);
  await screen.findByRole('heading', { level: 1, name: COMING_MANUAL.title });
  await screen.findByRole('table', { name: 'Editions' });
  expect(screen.queryByRole('button', { name: /edition|Withdraw|Upload/ })).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Procedures with steps from this manual' })).not.toBeInTheDocument();
  expect(MANUAL_ROWS.flatMap(({ id }) => api.asked(`GET ${MANUALS}/${id}/procedures`))).toEqual([]);
});
