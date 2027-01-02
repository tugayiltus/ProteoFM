// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { onParts } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { chooseAction, listOf, rowOf } from '../../../test/queries';
import {
  CERTIFICATE, FLOW_WORKS, INSURANCE, INVITED_PERSON, LEO, OLD_CONTRACT, onVendors, OVERVIEW, page, PUMP_CARE, SUBMITTED, VENDORS,
  YEARLY,
} from '../../../test/vendors';
import { REQUEST_CATEGORIES, WATER } from '../../../test/workCatalog';

const ONE = `${VENDORS}/${PUMP_CARE.id}`;
const PAGE = `/vendors/${PUMP_CARE.id}`;
const NOTICE = /^No contract is in force|has expired\.$|^There is no email address/;
const PURCHASER = ['ViewVendors', 'ManageVendors', 'ViewStock', 'ViewLocations', 'ManagePersonalData'] as const;

const vendors = (more: Record<string, Handler | Reply> = {}, permissions: readonly (typeof PURCHASER)[number][] = PURCHASER) => (
  onVendors(onParts(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  }))).on(more)
);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const agree = async ({ user }: App, name: string) => {
  const question = within(await screen.findByRole('alertdialog', { name }));
  await user.click(question.getByRole('button', { name }));
};
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('the list warns about a paper apart from the contract', async () => {
  await openApp('/vendors', vendors());

  const line = await rowOf(PUMP_CARE.name);
  expect(line.getByRole('link', { name: PUMP_CARE.name })).toHaveAttribute('href', PAGE);
  expect(line.getByText('V-100')).toBeVisible();
  // Only the insurance is over. The contract holds.
  expect(line.getAllByText('Over')).toHaveLength(1);
  expect(line.getByText('Jan 31, 2026').parentElement).toHaveTextContent('Over');
  expect((await rowOf(FLOW_WORKS.name)).queryByText('Over')).toBeNull();
});

test('search, state and page stand in the address and go to the server', async () => {
  const server = vendors();
  await openApp('/vendors?search=pump&state=active&page=2', server);

  await rowOf(PUMP_CARE.name);
  const asked = new URLSearchParams(server.asked(`GET ${VENDORS}`).at(-1));
  expect(Object.fromEntries(asked)).toMatchObject({ search: 'pump', isActive: 'true', page: '2' });
});

test('whoever may only look adds and changes nothing', async () => {
  const app = await openApp('/vendors', vendors({ [`GET ${ONE}`]: () => ({ ...PUMP_CARE, canEdit: false }) }, ['ViewVendors']));
  await rowOf(PUMP_CARE.name);
  expect(screen.queryByRole('link', { name: 'Add a vendor' })).toBeNull();

  await app.user.click(screen.getByRole('link', { name: PUMP_CARE.name }));
  await screen.findByRole('heading', { level: 1, name: PUMP_CARE.name });
  expect(screen.queryByRole('button', { name: 'Deactivate' })).toBeNull();
  await app.user.click(screen.getByRole('tab', { name: 'Contracts' }));
  await rowOf(YEARLY.name);
  expect(screen.queryByRole('button', { name: 'Add a contract' })).toBeNull();
  expect(screen.queryByRole('button', { name: `Actions for ${YEARLY.name}` })).toBeNull();
});

test('the page shows the contact, the coverage and the related records', async () => {
  await openApp(PAGE, vendors());

  expect(await screen.findByRole('link', { name: /pumpcare\.test/ })).toHaveAttribute('href', PUMP_CARE.website);
  expect(screen.getByText('Mia Lang')).toBeVisible();
  expect(screen.getByText(SITE.name)).toBeVisible();
  expect(screen.getByText(WATER.name)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Shaft seal' })).toHaveAttribute('href', `/parts/${PUMP_CARE.parts[0]?.id}`);
  // This person may not open assets, so the name stands without a link.
  const [asset] = PUMP_CARE.assets;
  expect(screen.getByText(asset?.name ?? '')).toBeVisible();
  expect(screen.queryByRole('link', { name: asset?.name ?? '' })).toBeNull();
});

test('without amounts the page says so and shows no zero', async () => {
  await openApp(PAGE, vendors());

  expect(await screen.findByText('No amounts are recorded for you to see')).toBeVisible();
  expect(screen.getByText('3 of 4 in time')).toBeVisible();
  expect(screen.getByText('Nothing measured yet')).toBeVisible();
  expect(screen.getByText('4.5 of 5, from 2 ratings')).toBeVisible();
  expect(screen.queryByText(/€|0\.00/)).toBeNull();
});

test('the spending shows exactly the amounts that the server gives', async () => {
  await openApp(PAGE, vendors({ [`GET ${ONE}/overview`]: () => ({ ...OVERVIEW, spending: [{ currency: 'EUR', amount: 1250 }, { currency: 'TRY', amount: 300 }] }) }));

  expect(await screen.findByText('€1,250.00')).toBeVisible();
  expect(screen.getByText(/TRY.300\.00/)).toBeVisible();
});

test('a new vendor needs a name and a site', async () => {
  const save = `POST ${VENDORS}`;
  const server = vendors({ [save]: () => PUMP_CARE });
  const app = await openApp('/vendors/new', server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Name/ }), '  Pump Care ');
  await press(app, 'Save');
  expect(server.sent(save)).toEqual([]);

  const sites = await screen.findByRole('button', { name: /^Sites covered/ });
  await app.user.click(sites);
  await app.user.click(await listOf(sites).findByRole('option', { name: SITE.name, hidden: true }));
  await press(app, 'Save');
  await screen.findByRole('heading', { level: 1, name: PUMP_CARE.name });
  expect(server.sent(save)).toEqual([expect.objectContaining({
    kind: 'Service', name: 'Pump Care', facilityIds: [SITE.id], categoryIds: [], partIds: [], assetIds: [], website: null,
  })]);
  expect(app.address()).toBe(PAGE);
});

test('a change of somebody else keeps what was typed', async () => {
  const app = await openApp(`${PAGE}/edit`, vendors({ [`PUT ${ONE}`]: () => problem(409, 'version.conflict') }));
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await app.user.clear(name);
  await app.user.type(name, 'Pump Care North');
  await press(app, 'Save');

  expect(await screen.findByRole('button', { name: 'Load the current version' })).toBeVisible();
  expect(name).toHaveValue('Pump Care North');
});

test('the contact is deleted only after a question', async () => {
  const clear = `POST ${ONE}/clear-contact`;
  const server = vendors({ [clear]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, 'Delete contact data');
  expect(server.sent(clear)).toEqual([]);
  await agree(app, 'Delete contact data');
  await waitFor(() => expect(server.sent(clear)).toEqual([{ version: PUMP_CARE.version }]));
});

test('a contract shows its targets, and one that ended early says why', async () => {
  await openApp(`${PAGE}?tab=contracts`, vendors());

  const line = await rowOf(YEARLY.name);
  expect(line.getByText('In force')).toBeVisible();
  expect(line.getByText('4:00')).toBeVisible();
  expect(line.getByText('24:00')).toBeVisible();
  const old = await rowOf('Trial service');
  expect(old.getByText('Ended early')).toBeVisible();
  expect(old.getByText(/Too slow/)).toBeVisible();
});

test('a contract near its end is marked for renewal', async () => {
  // So many days that the warning has begun long ago.
  const soon = { ...YEARLY, noticeDays: 40_000 };
  await openApp(`${PAGE}?tab=contracts`, vendors({ [`GET ${ONE}/contracts`]: () => page([soon]) }));

  expect((await rowOf(YEARLY.name)).getByText('Renew soon')).toBeVisible();
});

test('a contract ends early only with a reason', async () => {
  const end = `POST ${ONE}/contracts/${YEARLY.id}/end`;
  const server = vendors({ [end]: () => undefined });
  const app = await openApp(`${PAGE}?tab=contracts`, server);
  await rowOf(YEARLY.name);
  await chooseAction(app.user, YEARLY.name, 'End contract early');
  const dialog = await dialogOf('End contract early');
  await app.user.click(dialog.getByRole('button', { name: 'End contract early' }));
  expect(server.sent(end)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Too slow');
  await app.user.click(dialog.getByRole('button', { name: 'End contract early' }));
  await waitFor(() => expect(server.sent(end)).toEqual([{ reason: 'Too slow', version: YEARLY.version }]));
  await closed();
});

test('an expired paper is marked, and one without an end is not', async () => {
  await openApp(`${PAGE}?tab=documents`, vendors());

  const [insurance, certificate] = within(await screen.findByRole('list', { name: 'Documents' })).getAllByRole('listitem') as [HTMLElement, HTMLElement];
  expect(insurance).toHaveTextContent(INSURANCE.name);
  expect(insurance).toHaveTextContent('Expired');
  expect(certificate).toHaveTextContent(CERTIFICATE.name);
  expect(certificate).toHaveTextContent('Has no end');
  expect(certificate).not.toHaveTextContent('Expired');
});

test('a person is invited for chosen jobs and a limited time', async () => {
  const invite = `POST ${ONE}/accesses`;
  const server = vendors({ [invite]: () => INVITED_PERSON });
  const app = await openApp(`${PAGE}?tab=access`, server);
  await press(app, 'Invite a person');
  const dialog = await dialogOf('Invite a person');
  await app.user.type(dialog.getByRole('textbox', { name: /^Email/ }), 'kim@pumpcare.test');
  await app.user.type(dialog.getByRole('combobox', { name: /^Access until/ }), '2027-03-01{Enter}');
  const time = dialog.getByRole('textbox', { name: /^Access until/ });
  await app.user.clear(time);
  await app.user.type(time, '6:00 PM');
  await app.user.tab();
  const jobs = await dialog.findByRole('button', { name: /^Jobs that the person sees/ });
  await app.user.click(jobs);
  await app.user.click(await listOf(jobs).findByRole('option', { name: /Check the pump/, hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Invite a person', hidden: true }));

  await waitFor(() => expect(server.sent(invite)).toHaveLength(1));
  const [sent] = server.sent(invite) as [{ email: string; validUntil: string; jobIds: string[] }];
  expect(sent).toMatchObject({ email: 'kim@pumpcare.test', jobIds: [SUBMITTED.id], opensOrders: false });
  // The site is three hours ahead of UTC.
  expect(Date.parse(sent.validUntil)).toBe(Date.parse('2027-03-01T15:00:00Z'));
});

test('a person who answers the orders needs no job', async () => {
  const change = `PUT ${ONE}/accesses/${LEO.id}`;
  const server = vendors({ [change]: () => ({ ...LEO, jobIds: [], opensOrders: true, version: 3 }) });
  const app = await openApp(`${PAGE}?tab=access`, server);
  await press(app, 'Change the access of Leo Brandt');
  const dialog = await dialogOf('Change access');
  await app.user.click(dialog.getByRole('checkbox', { name: /^Sees and answers the purchase orders/, hidden: true }));
  await app.user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  expect(server.sent(change)[0]).toMatchObject({ opensOrders: true, version: LEO.version });
});

test('an invitation is sent again, and an access ends after a question', async () => {
  const resend = `POST ${ONE}/accesses/${INVITED_PERSON.id}/resend`;
  const end = `POST ${ONE}/accesses/${LEO.id}/end`;
  const server = vendors({ [resend]: () => undefined, [end]: () => undefined });
  const app = await openApp(`${PAGE}?tab=access`, server);
  await press(app, `Send again to ${INVITED_PERSON.email}`);
  expect(await screen.findByText(/The older link no longer works/)).toBeInTheDocument();
  expect(server.sent(resend)).toEqual([{ version: INVITED_PERSON.version }]);

  await press(app, 'End the access of Leo Brandt');
  expect(server.sent(end)).toEqual([]);
  await agree(app, 'End the access of Leo Brandt');
  await waitFor(() => expect(server.sent(end)).toEqual([{ version: LEO.version }]));
});

test('an unknown vendor is said plainly', async () => {
  await openApp(PAGE, vendors({ [`GET ${ONE}`]: () => problem(404, 'not_found') }));

  await expectAlert('This item does not exist any more.');
});

test('the page leads to what keeps the vendor from its next job, the most urgent first', async () => {
  const withoutContract = await openApp(PAGE, vendors({ [`GET ${ONE}/contracts`]: () => page([OLD_CONTRACT]) }));
  expect(await screen.findByText(/^No contract is in force/)).toBeVisible();
  expect(screen.queryByText('A document of this vendor has expired.')).toBeNull();
  await withoutContract.user.click(screen.getByRole('button', { name: 'Contracts' }));
  await waitFor(() => expect(withoutContract.address()).toContain('tab=contracts'));
  withoutContract.unmount();

  const withOldPaper = await openApp(PAGE, vendors());
  await screen.findByText('A document of this vendor has expired.');
  await withOldPaper.user.click(screen.getByRole('button', { name: 'Documents' }));
  await waitFor(() => expect(withOldPaper.address()).toContain('tab=documents'));
  withOldPaper.unmount();

  const silent = { ...PUMP_CARE, contactEmail: null, contactPhone: null };
  await openApp(PAGE, vendors({ [`GET ${ONE}`]: () => silent, [`GET ${ONE}/documents`]: () => page([CERTIFICATE]) }));
  expect(await screen.findByText('There is no email address and no phone number for this vendor.')).toBeVisible();
});

test('a vendor that lacks nothing, or that the person may not change, has no notice', async () => {
  const api = vendors({ [`GET ${ONE}/documents`]: () => page([CERTIFICATE]) });
  const complete = await openApp(PAGE, api);
  await screen.findByText('Mia Lang');
  await waitFor(() => expect(api.asked(`GET ${ONE}/documents`)).toHaveLength(1));
  expect(screen.queryByText(NOTICE)).toBeNull();
  complete.unmount();

  await openApp(PAGE, vendors({ [`GET ${ONE}`]: () => ({ ...PUMP_CARE, canEdit: false }) }));
  await screen.findByText('Mia Lang');
  expect(screen.queryByText(NOTICE)).toBeNull();
});
