// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, rowOf } from '../../../test/queries';
import { CAN, ECE, PUMP_CHECK } from '../../../test/workOrders';
import {
  ABSENCE, AFFECTED, AFFECTED_WORK, BOOKINGS, CAN_IMPACT, CAN_LEAVE, LEAVES, onWorkforce, OWN_LEAVES, PEOPLE, PUMP_BOOKING,
} from '../../../test/workforce';
import type { Permission } from '../../api/session';

const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const PLANNER: Permission[] = ['ViewLocations', 'ViewWorkOrders', 'ManageWorkOrders'];
const DECISION = `POST ${LEAVES}/${CAN_LEAVE.id}/decision`;
const IMPACT = `GET ${LEAVES}/${CAN_LEAVE.id}/impact`;
const MOVE = `POST ${BOOKINGS}/${PUMP_BOOKING.id}/move`;
const DAYS = 'Jan 20, 2027 to Jan 22, 2027';

const workforce = (more: Record<string, Handler | Reply> = {}) => onWorkforce(new FakeApi({
  'GET /me': may(...PLANNER),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const technician = (more: Record<string, Handler | Reply> = {}) => workforce({ 'GET /me': may('ViewWorkOrders'), ...more });

async function openLeave(server: FakeApi) {
  const app = await openApp('/workforce?tab=leave', server);
  await app.user.click((await rowOf(CAN.name)).getByRole('button', { name: `Look at the leave of ${CAN.name}` }));
  return { ...app, dialog: within(await screen.findByRole('dialog', { name: `Leave of ${CAN.name}` })) };
}

test('a planner sees the critical work and the people who could do it before the decision', async () => {
  const { dialog } = await openLeave(workforce());
  expect(await dialog.findByText('2 planned items fall on these days.')).toBeInTheDocument();
  expect(dialog.getByText('1 of them is critical.')).toBeInTheDocument();
  expect(dialog.getByText('Critical')).toBeInTheDocument();
  expect(dialog.getByRole('link', { name: `${PUMP_CHECK.number} · ${PUMP_CHECK.title}` })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(dialog.getByText(`Could do it instead: ${ECE.name} and 2 more`)).toBeInTheDocument();
  expect(dialog.getByRole('link', { name: 'Monthly pump service' })).toBeInTheDocument();
  expect(dialog.getByText('Nobody else fits.')).toBeInTheDocument();
  expect(dialog.queryByText(/^This list is not complete/)).not.toBeInTheDocument();
});

test('a look that ended early says so, also when it found nothing', async () => {
  const { dialog } = await openLeave(workforce({ [IMPACT]: () => ({ ...CAN_IMPACT, total: 0, critical: 0, conflicts: [], isComplete: false }) }));
  expect(await dialog.findByText(/^This list is not complete/)).toBeInTheDocument();
  expect(dialog.queryByText('Nothing is planned for the person on these days.')).not.toBeInTheDocument();
});

test('planned time of hidden work has no content, no deputies and no button', async () => {
  const [pump] = CAN_IMPACT.conflicts;
  const hidden = { ...pump, work: null, isCritical: false, deputies: [], deputyCount: 0 };
  const { dialog } = await openLeave(workforce({ [IMPACT]: () => ({ ...CAN_IMPACT, total: 1, critical: 0, conflicts: [hidden] }) }));
  expect(await dialog.findByText('Planned time whose content you cannot see')).toBeInTheDocument();
  expect(dialog.queryByText('Nobody else fits.')).not.toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: /^Assign/ })).not.toBeInTheDocument();
});

test('an approval is sent with the version that was seen, and the work stays open to be assigned again', async () => {
  let leave = CAN_LEAVE;
  let letGo = () => {};
  // The dialog moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const server = workforce({
    [IMPACT]: () => ({ ...CAN_IMPACT, leave }),
    [DECISION]: async () => {
      await gate;
      leave = { ...CAN_LEAVE, status: 'Approved', decidedAt: '2027-01-11T08:00:00Z', version: 2 };
      return { ...CAN_IMPACT, leave };
    },
  });
  const { user, dialog } = await openLeave(server);
  const approve = await dialog.findByRole('button', { name: 'Approve' });
  await user.click(approve);
  await waitFor(() => expect(approve).toHaveAttribute('aria-busy', 'true'));
  letGo();
  expect(await dialog.findByText(`The leave of ${CAN.name} is approved.`)).toBeInTheDocument();
  expect(server.sent(DECISION)).toEqual([{ version: 1, isApproved: true }]);
  expect(dialog.queryByRole('button', { name: 'Approve' })).not.toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Reject' })).not.toBeInTheDocument();
  expect(dialog.getByRole('button', { name: `Assign ${PUMP_CHECK.title} again` })).toBeInTheDocument();
  await waitFor(() => expect(dialog.getByRole('group', { name: `Leave of ${CAN.name}` })).toHaveFocus());
});

test('a rejection asks first', async () => {
  const server = workforce({ [DECISION]: () => CAN_IMPACT });
  const { user, dialog } = await openLeave(server);
  await user.click(await dialog.findByRole('button', { name: 'Reject' }));
  expect(server.sent(DECISION)).toEqual([]);
  await user.click(within(await screen.findByRole('alertdialog', { name: 'Reject' })).getByRole('button', { name: 'Reject' }));
  await waitFor(() => expect(server.sent(DECISION)).toEqual([{ version: 1, isApproved: false }]));
});

test('a planner cannot decide about the own leave while there is another one', async () => {
  const { user, dialog } = await openLeave(workforce({ [DECISION]: problem(409, 'schedule.own_leave') }));
  await user.click(await dialog.findByRole('button', { name: 'Approve' }));
  expect(await dialog.findByText('Another planner has to decide about your own leave.')).toBeInTheDocument();
  expect(dialog.getByRole('button', { name: 'Approve' })).toBeInTheDocument();
});

test('an own absence that is refused leads to the leave request', async () => {
  const server = workforce({ [`DELETE ${PEOPLE}/${CAN.id}/absences/${ABSENCE.id}`]: problem(409, 'schedule.own_leave') });
  const { user } = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(user, CAN.name, 'Absences');
  const dialog = within(await screen.findByRole('dialog', { name: 'Absences' }));
  const name = /^Remove the absence/;
  await user.click(dialog.getByRole('button', { name }));
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  expect(await dialog.findByRole('link', { name: 'Ask for leave instead' })).toHaveAttribute('href', '/workforce?tab=own');
});

test('affected work says why, and goes to somebody else only through the dialog', async () => {
  let isMoved = false;
  const server = workforce({
    [`GET ${AFFECTED}`]: () => (isMoved ? { items: [], total: 0 } : { items: [AFFECTED_WORK], total: 1 }),
    [MOVE]: () => {
      isMoved = true;
      return PUMP_BOOKING;
    },
  });
  const { user } = await openApp('/workforce?tab=affected', server);
  const row = await rowOf(PUMP_CHECK.title);
  expect(row.getByText(CAN.name)).toBeInTheDocument();
  expect(row.getByText(/^The person is not there at this time/)).toBeInTheDocument();
  expect(server.sent(MOVE)).toEqual([]);

  await user.click(row.getByRole('button', { name: `Assign ${PUMP_CHECK.title} again` }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Move' }));
  await user.click(await dialog.findByRole('button', { name: /^Person/ }));
  await user.click(await screen.findByRole('option', { name: ECE.name, hidden: true }));
  await waitFor(() => expect(dialog.getByRole('button', { name: /^Person/ })).toHaveTextContent(ECE.name));
  await user.click(dialog.getByRole('button', { name: 'Move' }));
  expect(await screen.findByText(`${PUMP_CHECK.title} was moved.`)).toBeInTheDocument();
  expect(server.sent(MOVE)).toMatchObject([{ version: PUMP_BOOKING.version, membershipId: ECE.id }]);
  expect(await screen.findByText('All planned work still fits its people.')).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a technician sees only the own part and asks for leave without a reason', async () => {
  const route = `POST ${LEAVES}`;
  const server = technician({ [`GET ${OWN_LEAVES}`]: () => ({ items: [], total: 0 }), [route]: () => CAN_LEAVE });
  const { user } = await openApp('/workforce', server);
  expect(await screen.findByText('You have not asked for leave.')).toBeInTheDocument();
  expect(screen.getByText(/nobody asks for one/)).toBeInTheDocument();
  expect(screen.queryByRole('tablist')).not.toBeInTheDocument();
  expect(screen.queryByRole('textbox', { name: /Reason/ })).not.toBeInTheDocument();
  expect(screen.getByText('certificate.pdf')).toBeInTheDocument();

  await user.type(screen.getByLabelText(/^First day/), '2027-01-20{Enter}');
  await user.type(screen.getByLabelText(/^Last day/), '2027-01-22{Enter}');
  await user.click(screen.getByRole('button', { name: 'Ask for leave' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ firstDay: '2027-01-20', lastDay: '2027-01-22' }]));
  expect(await screen.findByText(/^Your request waits for a decision/)).toBeInTheDocument();
});

test('leave is not asked for while a day cannot be read, and the day before it is not sent', async () => {
  const route = `POST ${LEAVES}`;
  const server = technician({ [`GET ${OWN_LEAVES}`]: () => ({ items: [], total: 0 }), [route]: () => CAN_LEAVE });
  const { user } = await openApp('/workforce', server);
  await user.type(await screen.findByLabelText(/^First day/), '2027-01-20{Enter}');
  await user.type(screen.getByLabelText(/^Last day/), '2027-01-22{Enter}');
  await user.type(screen.getByLabelText(/^Last day/), 'soon{Enter}');
  await user.click(screen.getByRole('button', { name: 'Ask for leave' }));
  await waitFor(() => expect(screen.getByLabelText(/^Last day/)).toBeInvalid());
  expect(server.sent(route)).toEqual([]);
});

test('an own leave is cancelled after a question', async () => {
  const route = `POST ${LEAVES}/${CAN_LEAVE.id}/cancel`;
  const server = technician({ [route]: () => ({ ...CAN_LEAVE, status: 'Cancelled', version: 2 }) });
  const { user } = await openApp('/workforce?tab=own', server);
  const name = `Cancel the leave from ${DAYS}`;
  expect(await screen.findByText(DAYS)).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name }));
  expect(server.sent(route)).toEqual([]);
  await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 1 }]));
});

test.each(['Rejected', 'Cancelled'] as const)('a leave that is %s cannot be cancelled', async (status) => {
  await openApp('/workforce?tab=own', technician({ [`GET ${OWN_LEAVES}`]: () => ({ items: [{ ...CAN_LEAVE, status }], total: 1 }) }));
  expect(await screen.findByText(status)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /^Cancel the leave/ })).not.toBeInTheDocument();
});
