// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';
import { SENT_FORM } from '../../../test/requestCatalog';
import { WAITING } from '../../../test/requests';
import { TEAMS } from '../../../test/teams';
import { INSPECTION, SERVICE_REQUEST, WATER, WORK_TYPES } from '../../../test/workCatalog';
import { ECE, PUMP_CHECK } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/approvals`;
const APPROVE = `POST ${ORG}/work-orders/${WAITING.id}/approve`;
const REJECT = `POST ${ORG}/work-orders/${WAITING.id}/reject`;
const GUEST_READS = /Guests do not see this text/;
const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders', 'CreateRequests'] as const;

const queue = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: PLANNER.map((permission) => ({ permission, facilityIds: null })) }),
  [LIST]: () => ({ items: [WAITING], total: 1 }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [ECE], total: 1 }),
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: [], total: 0 }),
  ...more,
});

type App = Awaited<ReturnType<typeof openApp>>;

async function decide({ user }: App) {
  await user.click((await rowOf(WAITING.title)).getByRole('button', { name: `Decide on ${WAITING.title}` }));
  return within(await screen.findByRole('dialog', { name: WAITING.title }));
}

test('the filters go to the server, and the age becomes a time', async () => {
  const server = queue();
  await openApp(`/operations/approvals?search=water&site=${SITE.id}&category=${WATER.id}&age=3`, server);
  expect((await rowOf(WAITING.title)).getByText('Bora Kaya')).toBeInTheDocument();
  const asked = new URLSearchParams(server.asked(LIST)[0]);
  expect(asked.get('search')).toBe('water');
  expect(asked.get('facilityId')).toBe(SITE.id);
  expect(asked.get('categoryId')).toBe(WATER.id);
  const waited = Date.now() - Date.parse(asked.get('createdBefore') ?? '');
  expect(Math.round(waited / 3_600_000)).toBe(72);
});

test('a request says for how many days it waits, and a new one says nothing', async () => {
  const hoursAgo = (hours: number) => new Date(Date.now() - hours * 3_600_000).toISOString();
  const fresh = { ...WAITING, id: 'fresh', title: 'Lamp is broken', createdAt: hoursAgo(2) };
  await openApp('/operations/approvals', queue({
    [LIST]: () => ({ items: [{ ...WAITING, createdAt: hoursAgo(50) }, fresh], total: 2 }),
  }));
  expect((await rowOf(WAITING.title)).getByText('Waiting for 2 days')).toBeInTheDocument();
  expect((await rowOf(fresh.title)).queryByText(/^Waiting for/)).toBeNull();
});

test('the filter offers every category, also those of a later answer', async () => {
  const many = Array.from({ length: 101 }, (_, index) => ({ ...WATER, id: `category-${index}`, name: `Category ${index}` }));
  const categories = `GET ${ORG}/request-categories`;
  const server = queue();
  server.on({
    [categories]: () => {
      const asked = new URLSearchParams(server.asked(categories).at(-1));
      const page = Number(asked.get('page'));
      const size = Number(asked.get('pageSize'));
      return { items: many.slice((page - 1) * size, page * size), total: many.length };
    },
  });
  const app = await openApp('/operations/approvals', server);
  await app.user.click(await screen.findByRole('button', { name: /^Category/ }));
  await app.user.click(await screen.findByRole('option', { name: 'Category 100', hidden: true }));
  await waitFor(() => expect(app.address()).toBe('/operations/approvals?category=category-100'));
});

test('the decision shows similar records and approves with priority, type, person and team', async () => {
  const server = queue({ [APPROVE]: () => ({ id: WAITING.id, number: WAITING.number, status: 'Open', version: 2 }) });
  const app = await openApp('/operations/approvals', server);
  const dialog = await decide(app);
  expect(within(dialog.getByRole('list', { name: 'Similar records' })).getByText('Pump is loud')).toBeInTheDocument();
  const type = dialog.getByRole('combobox', { name: /^Work type/ });
  await app.user.clear(type);
  await app.user.type(type, 'Inspection');
  await app.user.click(await screen.findByRole('option', { name: 'Inspection', hidden: true }));
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Person/ }), ECE.name);
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Team/ }), TEAMS[0]?.name ?? '');
  await app.user.type(dialog.getByRole('textbox', { name: /^Message/ }), 'Tomorrow');
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  await waitFor(() => expect(server.sent(APPROVE)).toEqual([{
    version: 1, priority: 'VeryHigh', workTypeId: INSPECTION.id, assignment: { assigneeId: ECE.id, teamId: TEAMS[0]?.id, departmentId: null },
    message: 'Tomorrow', internalNote: null,
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: WAITING.title })).toBeNull());
  expect(server.asked(LIST)).toHaveLength(2);
});

test('a rejection needs a reason', async () => {
  const server = queue({ [REJECT]: () => ({ id: WAITING.id, number: WAITING.number, status: 'Rejected', version: 2 }) });
  const app = await openApp('/operations/approvals', server);
  const dialog = await decide(app);
  await app.user.click(dialog.getByRole('radio', { name: 'Reject' }));
  await app.user.click(dialog.getByRole('button', { name: 'Reject' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Not ours');
  await app.user.type(dialog.getByRole('textbox', { name: /^Internal note/ }), 'Sent twice');
  await app.user.click(dialog.getByRole('button', { name: 'Reject' }));
  await waitFor(() => expect(server.sent(REJECT)).toEqual([{ version: 1, reason: 'Not ours', internalNote: 'Sent twice' }]));
});

test('the decision on the request of a guest says that no guest reads its texts', async () => {
  const guest = { ...WAITING, isGuest: true, requesterName: '' };
  const app = await openApp('/operations/approvals', queue({ [LIST]: () => ({ items: [guest], total: 1 }) }));
  expect((await rowOf(WAITING.title)).getByText('A guest without an account')).toBeInTheDocument();
  const dialog = await decide(app);
  expect(dialog.getByText('A guest without an account')).toBeInTheDocument();
  expect(dialog.getByRole('textbox', { name: /^Message/ })).toHaveAccessibleDescription(GUEST_READS);
  await app.user.click(dialog.getByRole('radio', { name: 'Reject' }));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveAccessibleDescription(GUEST_READS);
  expect(dialog.queryByText('The person who asked reads this.')).toBeNull();
});

test('a decision that came too late is told and loads the list again', async () => {
  const server = queue({ [APPROVE]: () => problem(409, 'work_order.wrong_status') });
  const app = await openApp('/operations/approvals', server);
  const dialog = await decide(app);
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  await expectAlert('already been decided');
  expect(server.sent(APPROVE)).toEqual([expect.objectContaining({ workTypeId: SERVICE_REQUEST.id })]);
  server.on({ [LIST]: () => ({ items: [], total: 0 }) });
  await app.user.click(dialog.getByRole('button', { name: 'Load the current version' }));
  expect(await screen.findByText('No request waits for a decision here.')).toBeInTheDocument();
  expect(screen.getByText(new RegExp(`^“${WAITING.title}” does not wait here any more`))).toBeInTheDocument();
});

test('filters whose choices cannot be read are told', async () => {
  await openApp('/operations/approvals', queue({ [`GET ${ORG}/departments`]: () => problem(500, 'server.error') }));
  await rowOf(WAITING.title);
  expect(await screen.findByRole('alert')).toBeInTheDocument();
});

test('the answers of the form stand beside the decision', async () => {
  const app = await openApp('/operations/approvals', queue({
    [LIST]: () => ({ items: [{ ...WAITING, hasForm: true }], total: 1 }),
    [`GET ${ORG}/work-orders/${WAITING.id}`]: () => ({ ...PUMP_CHECK, id: WAITING.id, form: SENT_FORM }),
  }));
  const dialog = await decide(app);
  expect(await dialog.findByText('POS-17')).toBeInTheDocument();
  expect(dialog.getByText('Fault type')).toBeInTheDocument();
});

test('who does not handle a confidential category sees no answer, and not how many there are', async () => {
  // The list is from before the category became confidential. For this person the request does not exist any more.
  const app = await openApp('/operations/approvals', queue({
    [LIST]: () => ({ items: [{ ...WAITING, hasForm: true }], total: 1 }),
    [`GET ${ORG}/work-orders/${WAITING.id}`]: () => problem(404, 'not_found'),
  }));
  const dialog = await decide(app);
  expect(await dialog.findByText('This item does not exist any more.')).toBeInTheDocument();
  for (const { section, label } of SENT_FORM.fields) {
    expect(dialog.queryByText(section)).toBeNull();
    expect(dialog.queryByText(label)).toBeNull();
  }

  expect(dialog.queryByText(SENT_FORM.title)).toBeNull();
  expect(dialog.queryByText(/answer/i)).toBeNull();
});

test('a refused choice gets the focus at its first option', async () => {
  const app = await openApp('/operations/approvals', queue({
    [APPROVE]: () => problem(400, 'validation.failed', { errors: { decision: ['invalid'] } }),
  }));
  const dialog = await decide(app);
  await app.user.click(dialog.getByRole('button', { name: 'Approve' }));
  await waitFor(() => expect(dialog.getByRole('radio', { name: 'Approve' })).toHaveFocus());
});
