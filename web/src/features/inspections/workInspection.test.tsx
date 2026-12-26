// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { FAILED, INSPECTIONS, inspectionServer, OPEN } from '../../../test/inspections';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { PUMP_CHECK, sideRoutes } from '../../../test/workOrders';
import { BOUND } from '../../../test/workProcedure';
import type { WorkOrderDetails } from '../workOrders/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const LIST = `GET ${INSPECTIONS}`;
const CREATE = `POST ${INSPECTIONS}`;
const MISSING = 'The work was handed in without a completed inspection.';
const TECHNICIAN = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
const PLANNER = account({ permissions: [
  { permission: 'ViewWorkOrders', facilityIds: null }, { permission: 'ManageWorkOrders', facilityIds: null },
] });
const RUNNING: WorkOrderDetails = { ...BOUND, status: 'InProgress', canWork: true, canBindProcedure: false };
const DELIVERED: WorkOrderDetails = { ...RUNNING, status: 'PendingReview', canWork: false };
const items = (all: object[]) => ({ items: all, total: all.length });

const server = (work: WorkOrderDetails, more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': TECHNICIAN,
  ...sideRoutes(ONE),
  ...inspectionServer().routes,
  [LIST]: () => items([]),
  [`GET ${ONE}`]: () => work,
  [`GET ${ONE}/history`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  ...more,
});

test('the technician starts the inspection from the work', async () => {
  const api = server(RUNNING, { [CREATE]: () => inspectionServer().details() });
  const { user, address } = await openApp(PAGE, api);
  await user.click(await screen.findByRole('button', { name: 'Start the inspection' }));
  await waitFor(() => expect(address()).toBe(`/inspections/${OPEN.id}`));
  expect(api.sent(CREATE)).toEqual([{ workOrderId: PUMP_CHECK.id }]);
  expect(new URLSearchParams(api.asked(LIST)[0]).get('workOrderId')).toBe(PUMP_CHECK.id);
});

test('an inspection that has begun is continued and not started again', async () => {
  await openApp(PAGE, server(RUNNING, { [LIST]: () => items([OPEN]) }));
  expect(await screen.findByRole('link', { name: 'Pump round' })).toHaveAttribute('href', `/inspections/${OPEN.id}`);
  expect(screen.queryByRole('button', { name: 'Start the inspection' })).not.toBeInTheDocument();
});

test('a planner is told that work was handed in without an inspection', async () => {
  await openApp(PAGE, server(DELIVERED, { 'GET /me': PLANNER }));
  expect(await screen.findByText(MISSING)).toBeInTheDocument();
});

test('an open inspection does not count as a completed one, and a finished one does', async () => {
  const { unmount } = await openApp(PAGE, server(DELIVERED, { 'GET /me': PLANNER, [LIST]: () => items([OPEN]) }));
  expect(await screen.findByText(MISSING)).toBeInTheDocument();
  unmount();
  await openApp(PAGE, server(DELIVERED, { 'GET /me': PLANNER, [LIST]: () => items([FAILED]) }));
  expect(await screen.findByText('Failed')).toBeInTheDocument();
  expect(screen.queryByText(MISSING)).not.toBeInTheDocument();
});

test('work without a procedure has no inspection', async () => {
  const api = server({ ...RUNNING, procedure: null });
  await openApp(PAGE, api);
  expect(await screen.findByRole('heading', { level: 1, name: PUMP_CHECK.title })).toBeInTheDocument();
  expect(screen.queryByRole('group', { name: 'Inspection' })).not.toBeInTheDocument();
  expect(api.asked(LIST)).toEqual([]);
});
