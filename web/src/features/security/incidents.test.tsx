// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { chosenFile } from '../../../test/files';
import { BUILDING, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { INCIDENTS, incidentServer, onSecurity, OPEN_INCIDENT, RESOLVED_INCIDENT } from '../../../test/security';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';

const LIST = `GET ${INCIDENTS}`;
const CREATE = `POST ${INCIDENTS}`;
const PAGE = `/security/incidents/${OPEN_INCIDENT.id}`;
const ONE = `${INCIDENTS}/${OPEN_INCIDENT.id}`;
const RESOLVED = `${INCIDENTS}/${RESOLVED_INCIDENT.id}`;
const GUARD = account({ permissions: [{ permission: 'HandleIncidents', facilityIds: null }] });

const server = (more: Record<string, Handler | Reply> = {}) => onSecurity(new FakeApi({
  'GET /me': GUARD,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const dialogOf = async () => within(await screen.findByRole('dialog'));
type User = Awaited<ReturnType<typeof openApp>>['user'];

async function choose(user: User, field: HTMLElement, name: string) {
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name, hidden: true }));
}

test('the list shows severity, state and who holds an incident, and keeps its filters in the address', async () => {
  const api = server();
  const { user, address } = await openApp(`/security/incidents?site=${SITE.id}`, api);
  const open = await rowOf(OPEN_INCIDENT.title);
  expect(open.getByRole('link', { name: OPEN_INCIDENT.title })).toHaveAttribute('href', PAGE);
  expect(open.getByText('High')).toBeInTheDocument();
  expect(open.getByText('Open')).toBeInTheDocument();
  expect(open.getByText('No response yet')).toBeInTheDocument();
  const resolved = await rowOf(RESOLVED_INCIDENT.title);
  expect(resolved.getByText('Waits for review')).toBeInTheDocument();
  expect(resolved.queryByText('No response yet')).not.toBeInTheDocument();

  await choose(user, screen.getByRole('combobox', { name: /^Severity/ }), 'Critical');
  await waitFor(() => expect(address()).toBe(`/security/incidents?site=${SITE.id}&severity=Critical`));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(api.asked(LIST).at(-1)))).toMatchObject({ facilityId: SITE.id, severity: 'Critical' }));
});

test('an incident is recorded with its place and its time on the clocks of the site', async () => {
  const api = server({ [CREATE]: () => ({ id: OPEN_INCIDENT.id }) });
  const { user, address } = await openApp(`/security/incidents?site=${SITE.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Record an incident' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(1);
  expect(api.sent(CREATE)).toEqual([]);

  await choose(user, dialog.getByRole('button', { name: /^Place/ }), BUILDING.name);
  await choose(user, dialog.getByRole('combobox', { name: /^Severity/ }), 'High');
  await user.type(dialog.getByRole('textbox', { name: /^What happened/ }), ' The back door was forced ');
  await user.type(dialog.getByRole('textbox', { name: /^Description/ }), 'Nothing is missing.');
  await user.type(dialog.getByRole('combobox', { name: /^Time of the incident/ }), '2027-01-04{Enter}');
  const time = dialog.getByRole('textbox', { name: /^Time of the incident/ });
  await user.clear(time);
  await user.type(time, '10:40 PM');
  await user.tab();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  // The site stands in Istanbul, three hours before UTC.
  expect(api.sent(CREATE)).toEqual([{
    facilityId: SITE.id, locationId: BUILDING.id, severity: 'High', title: 'The back door was forced', description: 'Nothing is missing.',
    occurredAt: '2027-01-04T19:40:00.000Z',
  }]);
});

test('an incident is not recorded while its time cannot be read', async () => {
  const api = server({ [CREATE]: () => ({ id: OPEN_INCIDENT.id }) });
  const { user } = await openApp(`/security/incidents?site=${SITE.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Record an incident' }));
  const dialog = await dialogOf();
  await user.type(dialog.getByRole('textbox', { name: /^What happened/ }), 'The back door was forced');
  await user.type(dialog.getByRole('textbox', { name: /^Description/ }), 'Nothing is missing.');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Time of the incident/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectUnreadRefused();
  expect(api.sent(CREATE)).toEqual([]);
});

test('only sites where the person handles incidents are offered', async () => {
  const { user } = await openApp('/security/incidents', server({
    'GET /me': account({ permissions: [{ permission: 'HandleIncidents', facilityIds: [SITE.id] }] }),
  }));
  await user.click(await screen.findByRole('button', { name: 'Record an incident' }));
  const site = (await dialogOf()).getByRole('button', { name: /^Site/ });
  expect(site).toHaveTextContent(SITE.name);
  await user.click(site);
  expect((await listOf(site).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent)).toEqual([SITE.name]);
});

test('the first response ends the chain of notices, and the resolution waits for the review', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  const notices = within(await screen.findByRole('list', { name: 'Chain of notices' }));
  expect(notices.getByText('Guards')).toBeInTheDocument();
  expect(notices.getByText(/^2 people told/)).toBeInTheDocument();
  expect(screen.getByText(/^Next notice without a response: /)).toBeInTheDocument();
  // Whoever recorded or answered an incident is not offered its review.
  expect(screen.queryByRole('button', { name: 'Review' })).not.toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Respond' }));
  let dialog = await dialogOf();
  await user.type(dialog.getByRole('textbox', { name: /^What did you do/ }), ' The door is closed. ');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(await screen.findByText('No further notice will be sent.')).toBeInTheDocument();
  expect(within(screen.getByRole('list', { name: 'What was done' })).getByText('The door is closed.')).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Resolve' }));
  dialog = await dialogOf();
  await user.type(dialog.getByRole('textbox', { name: /^How was it resolved/ }), 'The lock is new.');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Waits for review')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Respond' })).not.toBeInTheDocument();
  expect(api.sent(`POST ${ONE}/respond`)).toEqual([{ text: 'The door is closed.' }]);
  expect(api.sent(`POST ${ONE}/resolve`)).toEqual([{ text: 'The lock is new.' }]);
});

test('the supervisor sends an incident back only with a reason', async () => {
  const api = server();
  const { user } = await openApp(`/security/incidents/${RESOLVED_INCIDENT.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Review' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('radio', { name: /^Send back/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect((await dialog.findAllByText('Fill in this field.')).length).toBeGreaterThan(0);
  expect(api.sent(`POST ${RESOLVED}/review`)).toEqual([]);

  await user.type(dialog.getByRole('textbox', { name: /^Note or reason/ }), 'A photo is missing.');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(api.sent(`POST ${RESOLVED}/review`)).toEqual([{ version: 4, isAccepted: false, text: 'A photo is missing.' }]);
  expect(await screen.findByText('Sent back')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Respond' })).toBeInTheDocument();
});

test('an accepted incident is closed and takes nothing more', async () => {
  const api = server();
  const { user } = await openApp(`/security/incidents/${RESOLVED_INCIDENT.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Review' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('radio', { name: /^Accept and close/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Reviewed and accepted')).toBeInTheDocument();
  expect(api.sent(`POST ${RESOLVED}/review`)).toEqual([{ version: 4, isAccepted: true, text: null }]);
  expect(screen.queryByRole('button', { name: 'Review' })).not.toBeInTheDocument();
  expect(screen.queryByLabelText(/^Photo or document/, { selector: 'input[type=file]' })).not.toBeInTheDocument();
});

test('evidence is added to the incident', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  const input = await screen.findByLabelText(/^Photo or document/, { selector: 'input[type=file]' });
  await user.upload(input, chosenFile('door.pdf', 'application/pdf'));
  await user.click(screen.getByRole('button', { name: 'Upload' }));
  expect(within(await screen.findByRole('list', { name: 'Evidence' })).getAllByRole('listitem')).toHaveLength(1);
  expect(api.asked(`POST ${ONE}/files`)).toEqual(['name=door.pdf']);
});

test('a review of an older state keeps the words and offers the current one', async () => {
  const api = server({ [`POST ${RESOLVED}/review`]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(`/security/incidents/${RESOLVED_INCIDENT.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Review' }));
  const dialog = await dialogOf();
  await user.click(dialog.getByRole('radio', { name: /^Accept and close/ }));
  await user.type(dialog.getByRole('textbox', { name: /^Note or reason/ }), 'Well done.');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByRole('button', { name: 'Load the current version' })).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^Note or reason/ })).toHaveValue('Well done.');
});

test('without the right an incident looks as if it did not exist', async () => {
  const { routes } = incidentServer();
  await openApp(PAGE, server({
    ...routes, 'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }), [`GET ${ONE}`]: () => problem(404, 'not_found'),
  }));
  await expectAlert('This item does not exist any more.');
  expect(document.body).not.toHaveTextContent(OPEN_INCIDENT.title);
  expect(document.querySelector('nav a[href="/security/incidents"]')).toBeNull();
});

test('a list of sites that cannot be read is said, because the button for a new incident is missing then', async () => {
  await openApp('/security/incidents', server({ [`GET /orgs/${NORTH.id}/locations/tree`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('button', { name: 'Record an incident' })).not.toBeInTheDocument();
});
