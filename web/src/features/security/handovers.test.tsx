// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { HANDOVERS, handoverServer, LATER_INCIDENT, onSecurity, OPEN_INCIDENT, RESOLVED_INCIDENT, WAITING_HANDOVER } from '../../../test/security';
import { CAN, ECE } from '../../../test/workOrders';

const PAGE = `/security/handovers/${WAITING_HANDOVER.id}`;
const ACCEPT = `POST ${HANDOVERS}/${WAITING_HANDOVER.id}/accept`;
const WITHDRAW = `POST ${HANDOVERS}/${WAITING_HANDOVER.id}/withdraw`;
const OFFER = `POST ${HANDOVERS}`;

const server = (more: Record<string, Handler | Reply> = {}) => onSecurity(new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'HandleIncidents', facilityIds: null }] }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);

test('each open incident stands in the handover and is named when the shift is accepted', async () => {
  const api = server();
  const { user } = await openApp(PAGE, api);
  const table = within(await screen.findByRole('table', { name: 'Incidents that go over' }));
  expect(table.getByRole('link', { name: OPEN_INCIDENT.title })).toHaveAttribute('href', `/security/incidents/${OPEN_INCIDENT.id}`);
  // What waits for its review is not over yet either.
  expect(table.getByRole('link', { name: RESOLVED_INCIDENT.title })).toBeInTheDocument();
  expect(screen.getByText(/The gate sticks\./)).toBeInTheDocument();

  await user.click(screen.getByRole('button', { name: 'Accept the shift with 2 incidents' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: /^Accept the shift/ })).not.toBeInTheDocument());
  expect(api.sent(ACCEPT)).toEqual([{ incidentIds: [OPEN_INCIDENT.id, RESOLVED_INCIDENT.id] }]);
  expect(screen.queryByText('Waits to be accepted')).not.toBeInTheDocument();
});

test('an incident that came meanwhile is shown before the shift can be accepted', async () => {
  const { routes, record } = handoverServer();
  const api = server(routes);
  const { user } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Accept the shift with 2 incidents' });
  record(LATER_INCIDENT);
  await user.click(button);
  await expectAlert('The open incidents changed meanwhile. Load the list again and look at it once more.');
  expect(await screen.findByRole('link', { name: LATER_INCIDENT.title })).toBeInTheDocument();

  await user.click(await screen.findByRole('button', { name: 'Accept the shift with 3 incidents' }));
  await waitFor(() => expect(screen.queryByRole('button', { name: /^Accept the shift/ })).not.toBeInTheDocument());
  expect(api.sent(ACCEPT)).toEqual([
    { incidentIds: [OPEN_INCIDENT.id, RESOLVED_INCIDENT.id] },
    { incidentIds: [OPEN_INCIDENT.id, RESOLVED_INCIDENT.id, LATER_INCIDENT.id] },
  ]);
});

test('whoever gave the shift can take it back after a question, but not accept it', async () => {
  const api = server(handoverServer({ mine: false }).routes);
  const { user } = await openApp(PAGE, api);
  const button = await screen.findByRole('button', { name: 'Withdraw the handover' });
  expect(screen.queryByRole('button', { name: /^Accept the shift/ })).not.toBeInTheDocument();
  await user.click(button);
  const question = within(await screen.findByRole('alertdialog'));
  expect(api.sent(WITHDRAW)).toEqual([]);
  await user.click(question.getByRole('button', { name: 'Withdraw the handover' }));
  expect(await screen.findByText('Withdrawn')).toBeInTheDocument();
  expect(api.calls.filter(({ route }) => route === WITHDRAW)).toHaveLength(1);
});

test('a shift that nobody else can take says so', async () => {
  const api = server({ [`GET /orgs/${NORTH.id}/security/people`]: () => [] });
  const { user } = await openApp(`/security/handovers?site=${SITE.id}`, api);
  await rowOf('Night');
  await user.click(screen.getByRole('button', { name: 'Hand over a shift' }));
  const dialog = within(await screen.findByRole('dialog'));
  expect(await dialog.findByText('Nobody else handles incidents at this site. The shift cannot be handed over.')).toBeInTheDocument();
});

test('a shift is offered only to other people who handle incidents at the site', async () => {
  const api = server({ [OFFER]: () => ({ id: WAITING_HANDOVER.id }) });
  const { user, address } = await openApp(`/security/handovers?site=${SITE.id}`, api);
  expect((await rowOf('Night')).getByText(ECE.name)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Hand over a shift' }));
  const dialog = within(await screen.findByRole('dialog'));
  await user.type(dialog.getByRole('textbox', { name: /^Shift that ends/ }), ' Night ');
  const receiver = dialog.getByRole('button', { name: /^Taken over by/ });
  await user.click(receiver);
  // Not the person herself, and nobody without the right.
  expect((await listOf(receiver).findAllByRole('option', { hidden: true })).map(({ textContent }) => textContent)).toEqual([CAN.name]);
  await user.click(listOf(receiver).getByRole('option', { name: CAN.name, hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(address()).toBe(PAGE));
  expect(api.sent(OFFER)).toEqual([{ facilityId: SITE.id, shift: 'Night', toUserId: CAN.id, note: null }]);
});
