// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CLOSED_OFF, FINDINGS, LEAKING, MECHANIC } from '../../../test/findings';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';
import { NIGHT } from '../../../test/teams';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { CLEANING } from '../../../test/workCatalog';
import { CAN, DRIP, JOB, PUMP_CHECK, sideRoutes, workItem } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${ORG}/work-orders/${JOB.id}`;
const PAGE = `/work-orders/${JOB.id}`;
const ADD = `POST ${ONE}/dependents`;
const LINK = `POST ${ONE}/dependents/link`;
const LINKS = { workOrderId: JOB.id, version: 7, main: null, dependents: [], canAdd: true, canLink: false };
const items = (all: object[]) => ({ items: all, total: all.length });
const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: [
  { permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds: null },
] });

const server = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': TECHNICIAN,
  [`GET ${ONE}`]: () => JOB,
  [`GET ${ONE}/history`]: () => items([{
    id: JOB.id, action: 'work_order.dependent_added', actorName: 'Ada Yılmaz', occurredAt: '2026-12-24T10:00:00Z', fromName: null, toName: null,
  }]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  ...sideRoutes(ONE),
  [`GET ${ONE}/dependents`]: () => LINKS,
  [`GET ${ORG}/work-types`]: () => items([CLEANING]),
  ...more,
});

async function openDialog(user: UserEvent, name: string) {
  await user.click(await screen.findByRole('button', { name }));
  return within(await screen.findByRole('dialog', { name }));
}
const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
const expectTitleFocused = () => waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());

test('a technician opens work for another team with a diagnosis and a reason', async () => {
  const api = server({ [`GET ${ONE}/dependents/teams`]: () => items([{ id: NIGHT.id, name: NIGHT.name }]), [ADD]: () => LINKS });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Open work for another team');
  // The choice of a person belongs to a planner.
  expect(dialog.queryByRole('combobox', { name: /^Person/ })).not.toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Subject/ }), 'Change the shaft');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Work type/ }), 'Cleaning');
  await user.type(dialog.getByRole('textbox', { name: /^Diagnosis/ }), 'The shaft is bent.');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The motor cannot turn.');
  await user.click(dialog.getByRole('button', { name: 'Open work for another team' }));
  expect(api.sent(ADD)).toEqual([]);
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Team/ }), 'Night shift');
  await user.click(dialog.getByRole('button', { name: 'Open work for another team' }));
  await expectClosed();
  expect(api.sent(ADD)).toEqual([{
    version: 7, title: 'Change the shaft', workTypeId: CLEANING.id, priority: 'High', dueAt: null, isRequired: true,
    assignment: { assigneeId: null, teamId: NIGHT.id, departmentId: null }, diagnosis: 'The shaft is bent.', reason: 'The motor cannot turn.',
  }]);
});

test('a planner chooses a person, and work that is not required does not hold the main work', async () => {
  const api = server({ 'GET /me': PLANNER, [`GET ${ORG}/work-orders/assignees`]: () => items([CAN]), [ADD]: () => LINKS });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Open work for another team');
  await user.type(dialog.getByRole('textbox', { name: /^Subject/ }), 'Paint the frame');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Work type/ }), 'Cleaning');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Person/ }), 'Can Demir');
  await user.type(dialog.getByRole('textbox', { name: /^Diagnosis/ }), 'Rust');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It spreads.');
  await user.click(dialog.getByRole('checkbox', { name: /^This work has to be finished first/ }));
  await user.click(dialog.getByRole('button', { name: 'Open work for another team' }));
  await expectClosed();
  expect(api.sent(ADD)).toEqual([expect.objectContaining({
    isRequired: false, assignment: { assigneeId: CAN.id, teamId: null, departmentId: null },
  })]);
});

test('work for another team is not opened while the time of its due date cannot be read', async () => {
  const api = server({ 'GET /me': PLANNER, [`GET ${ORG}/work-orders/assignees`]: () => items([CAN]) });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Open work for another team');
  await user.type(dialog.getByRole('textbox', { name: /^Subject/ }), 'Paint the frame');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Work type/ }), 'Cleaning');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Person/ }), 'Can Demir');
  await user.type(dialog.getByRole('textbox', { name: /^Diagnosis/ }), 'Rust');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It spreads.');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Due/ }));
  await user.click(dialog.getByRole('button', { name: 'Open work for another team' }));
  await expectUnreadRefused();
  expect(api.sent(ADD)).toEqual([]);
});

test('when the work takes no more work of others, the focus goes to the title', async () => {
  let isOpen = true;
  const api = server({
    'GET /me': PLANNER, [`GET ${ONE}/dependents`]: () => ({ ...LINKS, canAdd: isOpen, canLink: isOpen }),
    [`GET ${ORG}/work-orders`]: () => items([JOB, PUMP_CHECK].map(workItem)),
    [LINK]: () => {
      isOpen = false;
      return LINKS;
    },
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Link existing work');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Work/ }), `${PUMP_CHECK.number} ${PUMP_CHECK.title}`);
  await user.type(dialog.getByRole('textbox', { name: /^Diagnosis/ }), 'The shaft is bent.');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The motor cannot turn.');
  await user.click(dialog.getByRole('button', { name: 'Link existing work' }));
  await expectClosed();
  expect(screen.queryByRole('button', { name: 'Link existing work' })).not.toBeInTheDocument();
  await expectTitleFocused();
});

test('the page shows the state, the team, the due time and the reason of the other work, and the work above', async () => {
  const linked = ({ id, number, title }: typeof JOB) => ({ ...MECHANIC, number, details: { ...MECHANIC.details, workOrderId: id, title } });
  const main = { ...linked(PUMP_CHECK), teamName: null };
  await openApp(PAGE, server({ [`GET ${ONE}/dependents`]: () => ({
    ...LINKS, canAdd: false, main, dependents: [linked(DRIP)],
  }) }));
  const [other] = within(await screen.findByRole('list', { name: 'Work of other teams' })).getAllByRole('listitem');
  for (const text of ['Has to be finished first', 'Night shift', 'The shaft is bent.', 'The motor cannot turn.']) {
    expect(other).toHaveTextContent(text);
  }
  const above = within(screen.getByRole('list', { name: 'Needed by' }));
  expect(above.getByRole('link')).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(screen.queryByRole('button', { name: 'Open work for another team' })).not.toBeInTheDocument();
  expect(await screen.findByText('Work for another team was added')).toBeInTheDocument();
});

test('work that the person may not open shows its number, state and team without a link', async () => {
  await openApp(PAGE, server({ [`GET ${ONE}/dependents`]: () => ({ ...LINKS, main: { ...CLOSED_OFF, number: '2026-00032' }, dependents: [CLOSED_OFF] }) }));
  const below = await screen.findByRole('list', { name: 'Work of other teams' });
  const above = screen.getByRole('list', { name: 'Needed by' });
  for (const [list, number] of [[below, '2026-00031'], [above, '2026-00032']] as const) {
    for (const text of [number, 'In progress', 'Team: Night shift']) {
      expect(list).toHaveTextContent(text);
    }
    expect(list).not.toHaveTextContent(/Diagnosis|Reason|Responsible|finished first/);
    expect(within(list).queryByRole('link')).not.toBeInTheDocument();
  }
});

test('existing work is linked, and the page says why a circle is refused', async () => {
  const api = server({
    'GET /me': PLANNER, [`GET ${ONE}/dependents`]: () => ({ ...LINKS, canLink: true }),
    [`GET ${ORG}/work-orders`]: () => items([JOB, PUMP_CHECK].map(workItem)), [LINK]: () => problem(409, 'work_order.dependency_circle'),
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Link existing work');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Work/ }), `${PUMP_CHECK.number} ${PUMP_CHECK.title}`);
  await user.type(dialog.getByRole('textbox', { name: /^Diagnosis/ }), 'The shaft is bent.');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The motor cannot turn.');
  await user.click(dialog.getByRole('button', { name: 'Link existing work' }));
  await expectAlert('This work would depend on itself. Choose other work.');
  expect(api.sent(LINK)).toEqual([{
    version: 7, workOrderId: PUMP_CHECK.id, diagnosis: 'The shaft is bent.', reason: 'The motor cannot turn.', isRequired: true,
  }]);
});

test('whoever does the work reports a finding, and the page lists what was found', async () => {
  const report = `POST ${FINDINGS}`;
  const api = server({ [`GET ${FINDINGS}`]: () => items([LEAKING.item]), [report]: () => LEAKING });
  const { user } = await openApp(PAGE, api);
  expect(await screen.findByRole('link', { name: 'The seal leaks' })).toHaveAttribute('href', `/findings/${LEAKING.id}`);
  expect(api.asked(`GET ${FINDINGS}`)[0]).toContain(`workOrderId=${JOB.id}`);
  const dialog = await openDialog(user, 'Report a finding');
  await user.type(dialog.getByRole('textbox', { name: /^What is wrong/ }), 'The guard is loose');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(api.sent(report)).toEqual([{ workOrderId: JOB.id, title: 'The guard is loose', description: null, severity: 'Medium' }]);
});

test('when the person has no more part in the work after a report, the focus goes to the title', async () => {
  let isMine = true;
  const api = server({
    [`GET ${ONE}`]: () => ({ ...JOB, canWork: isMine }),
    [`POST ${FINDINGS}`]: () => {
      isMine = false;
      return LEAKING;
    },
  });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Report a finding');
  await user.type(dialog.getByRole('textbox', { name: /^What is wrong/ }), 'The guard is loose');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(screen.queryByRole('button', { name: 'Report a finding' })).not.toBeInTheDocument();
  await expectTitleFocused();
});
