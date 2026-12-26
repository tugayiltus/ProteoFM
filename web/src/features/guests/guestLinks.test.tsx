// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CREATED_GUEST_LINK, GUEST_LINK, GUEST_LINKS, OFFERED } from '../../../test/guests';
import { BUILDING, OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const PAGE = '/admin/guest-links';
const ROOT = `/orgs/${NORTH.id}/guest-links`;
const LIST = `GET ${ROOT}`;
const ADD = `POST ${ROOT}`;
const SERVICES = `GET ${ROOT}/services`;
const REVOKE = `POST ${ROOT}/${GUEST_LINK.id}/revoke`;
const PLACE = 'Main site › Laboratory';

function administration(more: Record<string, Handler | Reply> = {}, facilityIds: string[] | null = null) {
  const permissions: Permission[] = ['ManageLocations', 'ViewLocations'];
  return new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [LIST]: () => ({ items: GUEST_LINKS, total: GUEST_LINKS.length }),
    [SERVICES]: () => OFFERED,
    ...more,
  });
}

type App = Awaited<ReturnType<typeof openApp>>;

async function create({ user }: App) {
  await user.click(await screen.findByRole('button', { name: 'Create a link' }));
  return within(await screen.findByRole('dialog', { name: 'Create a link' }));
}

async function pick({ user }: App, field: HTMLElement, name: string) {
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name, hidden: true }));
}

test('the list says where a link leads, what it offers and how often it was used', async () => {
  await openApp(PAGE, administration());
  const row = await rowOf(PLACE);
  expect(row.getByText('POS fault, Vehicle for a trip')).toBeInTheDocument();
  expect(row.getByText('Until it is withdrawn')).toBeInTheDocument();
  expect(row.getByText(String(GUEST_LINK.requests))).toBeInTheDocument();
  // A withdrawn link has nothing left to do.
  expect((await rowOf(OTHER_SITE.name)).queryByRole('button')).toBeNull();
});

test('a new link names its place and services and is shown once with its QR code', async () => {
  const server = administration({ [ADD]: () => CREATED_GUEST_LINK });
  const app = await openApp(PAGE, server);
  const dialog = await create(app);
  await pick(app, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await app.user.click(await dialog.findByRole('checkbox', { name: 'POS fault' }));
  await app.user.click(dialog.getByRole('checkbox', { name: 'Vehicle for a trip' }));
  await pick(app, dialog.getByRole('button', { name: /^Place in the site/ }), BUILDING.name);
  await pick(app, dialog.getByRole('combobox', { name: /^How long it is valid/ }), '30 days');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByRole('textbox', { name: 'Link' })).toHaveValue(CREATED_GUEST_LINK.address);
  expect(screen.getByRole('img', { name: 'QR code of the link' })).toBeInTheDocument();
  expect(server.asked(SERVICES)[0]).toBe(`facilityId=${SITE.id}`);
  expect(server.sent(ADD)).toEqual([{ facilityId: SITE.id, locationId: BUILDING.id, definitionIds: OFFERED.map(({ id }) => id), validDays: 30 }]);
});

test('another site takes neither the place nor the services of the first one along', async () => {
  const server = administration({ [ADD]: () => CREATED_GUEST_LINK });
  const app = await openApp(PAGE, server);
  const dialog = await create(app);
  await pick(app, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  await app.user.click(await dialog.findByRole('checkbox', { name: 'POS fault' }));
  await pick(app, dialog.getByRole('button', { name: /^Place in the site/ }), BUILDING.name);
  await pick(app, dialog.getByRole('button', { name: /^Site/ }), OTHER_SITE.name);
  expect(await dialog.findByRole('checkbox', { name: 'POS fault' })).not.toBeChecked();
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(server.sent(ADD)).toEqual([]);
  await app.user.click(dialog.getByRole('checkbox', { name: 'POS fault' }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(ADD)).toEqual([
    { facilityId: OTHER_SITE.id, locationId: null, definitionIds: [OFFERED[0]?.id], validDays: null },
  ]));
});

test('who manages one site finds only that one, and a site without a fitting service says so', async () => {
  const app = await openApp(PAGE, administration({ [SERVICES]: () => [] }, [OTHER_SITE.id]));
  const dialog = await create(app);
  // The only site is chosen already.
  expect(await dialog.findByText(/^This site has no service that guests may use/)).toBeInTheDocument();
  expect(listOf(dialog.getByRole('button', { name: /^Site/ })).queryByRole('option', { name: SITE.name, hidden: true })).toBeNull();
});

test('a link is withdrawn after a question', async () => {
  const server = administration({ [REVOKE]: () => undefined });
  const app = await openApp(PAGE, server);
  await app.user.click((await rowOf(PLACE)).getByRole('button', { name: `Actions for the link to ${PLACE}` }));
  await app.user.click(await screen.findByRole('menuitem', { name: 'Withdraw', hidden: true }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(server.sent(REVOKE)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Withdraw' }));
  await waitFor(() => expect(server.sent(REVOKE)).toEqual([{ version: GUEST_LINK.version }]));
  await waitFor(() => expect(server.asked(LIST)).toHaveLength(2));
});

test('a link that somebody else has withdrawn is refused with the reason', async () => {
  const app = await openApp(PAGE, administration({ [REVOKE]: () => problem(409, 'guest.closed') }));
  await app.user.click((await rowOf(PLACE)).getByRole('button', { name: `Actions for the link to ${PLACE}` }));
  await app.user.click(await screen.findByRole('menuitem', { name: 'Withdraw', hidden: true }));
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Withdraw' }));
  await expectAlert('This link was already withdrawn.');
});
