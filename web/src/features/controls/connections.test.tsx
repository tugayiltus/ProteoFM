// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { BOOSTER, SCRAPPED } from '../../../test/assets';
import { CANCELLED_CONTROL, CERTIFICATES, CONTROLS, FAILED_CONTROL, lastControlsOf, onControls, REPEATED_CONTROL, YEARLY } from '../../../test/controls';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { JOB, PUMP_CHECK, sideRoutes } from '../../../test/workOrders';
import type { Permission } from '../../api/session';

const ORG = `/orgs/${NORTH.id}`;
const WORK = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const NO_GUARANTEE = 'This record is no guarantee that a law or a standard is met.';
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const WORKER = may('ViewWorkOrders');
const none = () => ({ items: [], total: 0 });

const server = (more: Record<string, Handler | Reply> = {}) => onControls(new FakeApi({
  'GET /me': may('ViewLocations', 'ViewMembers', 'ViewAssets', 'ManageAssets', 'ViewWorkOrders', 'ManageWorkOrders'),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/members`]: none,
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET ${ORG}/assets/${BOOSTER.id}/labels/current`]: undefined,
  [`GET ${ORG}/assets/${SCRAPPED.id}`]: () => SCRAPPED,
  [`GET ${ORG}/assets/${SCRAPPED.id}/labels/current`]: undefined,
  ...sideRoutes(WORK),
  [`GET ${WORK}`]: () => PUMP_CHECK,
  [`GET ${WORK}/history`]: none,
  [`GET ${WORK}/time-entries`]: none,
  [`GET ${WORK}/files`]: none,
})).on(more);
const compliance = async () => within(await screen.findByRole('tabpanel', { name: 'Compliance' }));

test('the card of an asset has its controls, certificates and measurements together', async () => {
  const api = server();
  const { user } = await openApp(`/assets/${BOOSTER.id}?tab=compliance`, api);
  const panel = await compliance();
  expect(await panel.findByRole('link', { name: YEARLY.title })).toHaveAttribute('href', `/checks/controls/${YEARLY.id}`);
  expect(await panel.findByRole('table', { name: 'Certificates' })).toBeInTheDocument();
  expect(await panel.findByRole('table', { name: 'Measurements' })).toBeInTheDocument();
  expect(panel.getByText(NO_GUARANTEE)).toBeInTheDocument();
  expect(api.asked(`GET ${CONTROLS}`)[0]).toContain(`assetId=${BOOSTER.id}`);
  expect(api.asked(`GET ${CERTIFICATES}`)[0]).toContain(`assetId=${BOOSTER.id}`);

  // The asset is known here, so the dialog does not ask for it.
  await user.click(panel.getByRole('button', { name: 'New control' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'New control' }));
  expect(dialog.getByText(`${BOOSTER.name} (${BOOSTER.code})`)).toBeInTheDocument();
  expect(dialog.queryByRole('combobox', { name: /^Site/ })).not.toBeInTheDocument();
});

test('an asset that is out of use keeps its records and takes no new ones', async () => {
  await openApp(`/assets/${SCRAPPED.id}?tab=compliance`, server());
  const panel = await compliance();
  expect(await panel.findByRole('table', { name: 'Controls' })).toBeInTheDocument();
  for (const name of ['New control', 'New certificate', 'Record a measurement']) {
    expect(panel.queryByRole('button', { name })).not.toBeInTheDocument();
  }
});

test('the work shows its last control, what was found, what prevents it, and the control after the correction', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}`, server({ 'GET /me': WORKER }));
  const list = within(await screen.findByRole('list', { name: 'Last control of the work' }));
  expect(list.getByText('Failed')).toBeInTheDocument();
  expect(list.getByText('Inspector: Ece Arslan')).toBeInTheDocument();
  expect(list.getByRole('link', { name: 'The seal leaks' })).toHaveAttribute('href', `/findings/${FAILED_CONTROL.findings[0]?.id}`);
  expect(list.getByText('Cause: The seal was old')).toBeInTheDocument();
  expect(list.getByText('What was done: New seal')).toBeInTheDocument();
  expect(list.getByText('What keeps it from happening again: Change it each year')).toBeInTheDocument();
  expect(list.getByRole('link', { name: `${JOB.number} ${JOB.title}` })).toHaveAttribute('href', `/work-orders/${JOB.id}`);
  // The control after the correction is a control of its own.
  expect(REPEATED_CONTROL.previousId).toBe(FAILED_CONTROL.id);
  expect(list.getAllByText('Repeated control')).toHaveLength(1);
  expect(list.getByText(`Cancelled: ${CANCELLED_CONTROL.cancelReason}`)).toBeInTheDocument();
  // The result is read here and never written.
  expect(list.queryByRole('button')).not.toBeInTheDocument();
});

test('work without a last control says nothing about it, and a failure to read it is told', async () => {
  const api = server({ 'GET /me': WORKER, [lastControlsOf(PUMP_CHECK.id)]: () => [] });
  const { unmount } = await openApp(`/work-orders/${PUMP_CHECK.id}`, api);
  await screen.findByRole('heading', { level: 1 });
  await waitFor(() => expect(api.asked(lastControlsOf(PUMP_CHECK.id))).toHaveLength(1));
  expect(screen.queryByRole('heading', { name: 'Last control of the work' })).not.toBeInTheDocument();
  unmount();

  await openApp(`/work-orders/${PUMP_CHECK.id}`, server({ 'GET /me': WORKER, [lastControlsOf(PUMP_CHECK.id)]: () => problem(404, 'not_found') }));
  expect(await screen.findByRole('heading', { name: 'Last control of the work' })).toBeInTheDocument();
});
