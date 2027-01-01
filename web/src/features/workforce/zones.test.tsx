// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, rowOf } from '../../../test/queries';
import { CAN } from '../../../test/workOrders';
import { LAB_ZONE, onWorkforce, WIDE_ZONE, ZONES } from '../../../test/workforce';
import type { Permission } from '../../api/session';

const PLANNER: Permission[] = ['ViewLocations', 'ViewWorkOrders', 'ManageWorkOrders'];
const planning = (facilityIds: string[] | null) => account({ permissions: PLANNER.map((permission) => ({ permission, facilityIds })) });
const zones = (more: Record<string, Handler | Reply> = {}) => onWorkforce(new FakeApi({
  'GET /me': planning(null),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const CHANGE = `PUT ${ZONES}/${LAB_ZONE.id}`;

test('a zone stands with its places, whole sites and people', async () => {
  await openApp('/workforce?tab=zones', zones());
  const lab = await rowOf(LAB_ZONE.name);
  expect(await lab.findByText(`${SITE.name} › ${BUILDING.name}`)).toBeInTheDocument();
  expect(lab.getByText(CAN.name)).toBeInTheDocument();
  const wide = await rowOf(WIDE_ZONE.name);
  expect(wide.getByText(`${SITE.name}, whole site`)).toBeInTheDocument();
  expect(wide.getByText(`${OTHER_SITE.name}, whole site`)).toBeInTheDocument();
});

test('a new zone starts with the whole site', async () => {
  const route = `POST ${ZONES}`;
  const server = zones({ [route]: () => LAB_ZONE });
  const { user } = await openApp('/workforce?tab=zones', server);
  await user.click(await screen.findByRole('button', { name: 'Add service zone' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add service zone' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Morning');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ name: 'Morning', places: [{ facilityId: SITE.id, locationId: null }] }]));
});

test('a changed zone keeps the site of each place, and a taken name says so', async () => {
  const server = zones({ [CHANGE]: problem(409, 'schedule.zone_name_taken') });
  const { user } = await openApp('/workforce?tab=zones', server);
  await rowOf(LAB_ZONE.name);
  await chooseAction(user, LAB_ZONE.name, 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit service zone' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('A service zone with this name already exists.')).toBeInTheDocument();
  expect(server.sent(CHANGE)).toEqual([
    { version: 6, isActive: true, name: `${LAB_ZONE.name} 2`, places: [{ facilityId: SITE.id, locationId: BUILDING.id }] },
  ]);
});

test('a zone goes out of use and keeps everything else', async () => {
  const server = zones({ [CHANGE]: () => ({ ...LAB_ZONE, isActive: false }) });
  const { user } = await openApp('/workforce?tab=zones', server);
  await rowOf(LAB_ZONE.name);
  await chooseAction(user, LAB_ZONE.name, 'Deactivate');
  await waitFor(() => expect(server.sent(CHANGE)).toEqual([{ version: 6, name: LAB_ZONE.name, places: LAB_ZONE.places, isActive: false }]));
});

test('the people of a zone are saved with the version that was seen', async () => {
  const route = `PUT ${ZONES}/${LAB_ZONE.id}/members`;
  const server = zones({ [route]: () => LAB_ZONE });
  const { user } = await openApp('/workforce?tab=zones', server);
  await rowOf(LAB_ZONE.name);
  await chooseAction(user, LAB_ZONE.name, 'Members');
  await user.click(within(await screen.findByRole('dialog', { name: 'Members' })).getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 6, memberIds: [CAN.id] }]));
});

test('a zone that reaches into a site of others is only shown', async () => {
  await openApp('/workforce?tab=zones', zones({ 'GET /me': planning([SITE.id]) }));
  const wide = await rowOf(WIDE_ZONE.name);
  expect(await wide.findByText('Includes a site whose work you do not plan')).toBeInTheDocument();
  expect(wide.queryByRole('button')).not.toBeInTheDocument();
  expect((await rowOf(LAB_ZONE.name)).getByRole('button', { name: `Actions for ${LAB_ZONE.name}` })).toBeInTheDocument();
});
