// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, rowOf } from '../../../test/queries';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { INSPECTION, WORK_TYPES } from '../../../test/workCatalog';
import { CAN, ECE } from '../../../test/workOrders';
import { ABSENCE, CAN_AT_WORK, ELECTRICAL, NIGHT_SHIFT, onWorkforce, OUTSIDE_ABSENCE, PEOPLE, POLICY, SHIFTS, SKILLS } from '../../../test/workforce';
import type { Permission } from '../../api/session';

const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const PLANNER: Permission[] = ['ViewLocations', 'ViewWorkOrders', 'ManageWorkOrders'];

const workforce = (more: Record<string, Handler | Reply> = {}) => onWorkforce(new FakeApi({
  'GET /me': may(...PLANNER),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
})).on(more);

test('people stand with their skills, work types and absences', async () => {
  await openApp('/workforce?tab=people', workforce());
  const can = await rowOf(CAN.name);
  expect(await can.findByText('Electrical work')).toBeInTheDocument();
  expect(can.getByText('All work types')).toBeInTheDocument();
  expect(can.getByText('Jan 22, 2027, 8:00 AM to Jan 22, 2027, 5:00 PM')).toBeInTheDocument();
  const ece = await rowOf(ECE.name);
  expect(ece.getByText('No skill')).toBeInTheDocument();
  expect(ece.getByText('No absence')).toBeInTheDocument();
});

test('the profile of a person is saved with the version that was seen', async () => {
  const route = `PUT ${PEOPLE}/${CAN.id}`;
  const server = workforce({ [route]: () => undefined });
  const app = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(app.user, CAN.name, 'Skills and work types');
  await app.user.click(within(await screen.findByRole('dialog')).getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 4, skillIds: [ELECTRICAL.id], workTypeIds: [] }]));
});

test('an absence can be removed after a question', async () => {
  const route = `DELETE ${PEOPLE}/${CAN.id}/absences/${ABSENCE.id}`;
  const server = workforce({ [route]: () => undefined });
  const app = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(app.user, CAN.name, 'Absences');
  const name = /^Remove the absence from Jan 22, 2027/;
  await app.user.click(within(await screen.findByRole('dialog', { name: 'Absences' })).getByRole('button', { name }));
  expect(server.asked(route)).toEqual([]);
  await app.user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  await waitFor(() => expect(server.asked(route)).toHaveLength(1));
});

test('an absence from an outside system says so and cannot be removed here', async () => {
  const person = { ...CAN_AT_WORK, absences: [OUTSIDE_ABSENCE, ABSENCE] };
  const app = await openApp('/workforce?tab=people', workforce({ [`GET ${PEOPLE}`]: () => ({ items: [person], total: 1 }) }));
  const row = await rowOf(CAN.name);
  expect(row.getByText('Jan 21, 2027, 8:00 AM to Jan 21, 2027, 5:00 PM, by an outside system')).toBeInTheDocument();
  expect(row.getByText('Jan 22, 2027, 8:00 AM to Jan 22, 2027, 5:00 PM')).toBeInTheDocument();
  await chooseAction(app.user, CAN.name, 'Absences');
  const dialog = within(await screen.findByRole('dialog', { name: 'Absences' }));
  expect(dialog.getByText('This came from an outside system. It can only be changed there.')).toBeInTheDocument();
  expect(dialog.getByRole('button', { name: /^Remove the absence from Jan 22, 2027/ })).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: /^Remove the absence from Jan 21, 2027/ })).toBeNull();
});

test('after an absence is removed, the focus goes to the absences that are left', async () => {
  let isRemoved = false;
  let letGo = () => {};
  // The dialog moves the focus when it stops waiting, so it has to wait first.
  const gate = new Promise<void>((resolve) => { letGo = resolve; });
  const server = workforce({
    [`GET ${PEOPLE}`]: () => ({ items: [isRemoved ? { ...CAN_AT_WORK, absences: [] } : CAN_AT_WORK], total: 1 }),
    [`DELETE ${PEOPLE}/${CAN.id}/absences/${ABSENCE.id}`]: async () => {
      await gate;
      isRemoved = true;
    },
  });
  const app = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(app.user, CAN.name, 'Absences');
  const name = /^Remove the absence from Jan 22, 2027/;
  const dialog = within(await screen.findByRole('dialog', { name: 'Absences' }));
  await app.user.click(dialog.getByRole('button', { name }));
  const confirm = within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name });
  await app.user.click(confirm);
  await waitFor(() => expect(confirm).toHaveAttribute('aria-busy', 'true'));
  letGo();
  expect(await dialog.findByText('No absence')).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name })).not.toBeInTheDocument();
  await waitFor(() => expect(dialog.getByRole('group', { name: 'Absences' })).toHaveFocus());
});

test('an absence needs a start and an end', async () => {
  const route = `POST ${PEOPLE}/${CAN.id}/absences`;
  const server = workforce({ [route]: () => undefined });
  const app = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(app.user, CAN.name, 'Absences');
  await app.user.click(within(await screen.findByRole('dialog', { name: 'Absences' })).getByRole('button', { name: 'Add absence' }));
  expect(server.sent(route)).toEqual([]);
});

test('an absence that was added is confirmed in the dialog', async () => {
  const route = `POST ${PEOPLE}/${CAN.id}/absences`;
  const server = workforce({ [route]: () => CAN });
  const app = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(app.user, CAN.name, 'Absences');
  const dialog = within(await screen.findByRole('dialog', { name: 'Absences' }));
  await app.user.type(dialog.getByRole('combobox', { name: /^Start/ }), '2027-01-20{Enter}');
  await app.user.type(dialog.getByRole('combobox', { name: /^End/ }), '2027-01-22{Enter}');
  await app.user.click(dialog.getByRole('button', { name: 'Add absence' }));
  expect(await dialog.findByText('The absence is recorded.')).toBeInTheDocument();
  expect(server.sent(route)).toHaveLength(1);
});

test('an absence is not added while the time of its end cannot be read', async () => {
  const server = workforce();
  const app = await openApp('/workforce?tab=people', server);
  await rowOf(CAN.name);
  await chooseAction(app.user, CAN.name, 'Absences');
  const dialog = within(await screen.findByRole('dialog', { name: 'Absences' }));
  await app.user.type(dialog.getByRole('combobox', { name: /^Start/ }), '2027-01-20{Enter}');
  await app.user.type(dialog.getByRole('combobox', { name: /^End/ }), '2027-01-22{Enter}');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^End/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Add absence' }));
  await expectUnreadRefused();
  expect(server.sent(`POST ${PEOPLE}/${CAN.id}/absences`)).toEqual([]);
});

test('a shift past midnight says so, and a new one is offered for the working week', async () => {
  const server = workforce({ [`POST ${SHIFTS}`]: () => NIGHT_SHIFT });
  const app = await openApp('/workforce?tab=shifts', server);
  const night = await rowOf('Night');
  expect(night.getByText('22:00 to 06:00')).toBeInTheDocument();
  expect(night.getByText('Ends on the next day')).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Add shift' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add shift' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Early');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`POST ${SHIFTS}`)).toEqual([
    { facilityId: SITE.id, name: 'Early', startMinute: 480, endMinute: 1020, weekdays: [1, 2, 3, 4, 5] },
  ]));
});

test('a shift is not saved while its start is no time, and the start before it is not sent', async () => {
  const server = workforce({ [`POST ${SHIFTS}`]: () => NIGHT_SHIFT });
  const app = await openApp('/workforce?tab=shifts', server);
  await rowOf('Night');
  await app.user.click(screen.getByRole('button', { name: 'Add shift' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add shift' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Early');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Start of the shift/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectUnreadRefused();
  expect(server.sent(`POST ${SHIFTS}`)).toEqual([]);
});

test('a shift goes out of use and keeps everything else', async () => {
  const route = `PUT ${SHIFTS}/${NIGHT_SHIFT.id}`;
  const server = workforce({ [route]: () => undefined });
  const app = await openApp('/workforce?tab=shifts', server);
  await rowOf('Night');
  await chooseAction(app.user, 'Night', 'Deactivate');
  await waitFor(() => expect(server.sent(route)).toEqual([
    { version: 5, name: 'Night', startMinute: 1320, endMinute: 360, weekdays: [3], isActive: false },
  ]));
});

test('only who keeps the catalogs changes skills', async () => {
  const first = await openApp('/workforce?tab=skills', workforce());
  expect(await screen.findByText(/^Skills count in all sites/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Add skill' })).toBeNull();
  expect(first.address()).toContain('tab=skills');
});

test('a skill names the work that needs it', async () => {
  const route = `PUT ${SKILLS}/${ELECTRICAL.id}`;
  const server = workforce({ 'GET /me': may(...PLANNER, 'ManageCategories'), [route]: () => undefined });
  const app = await openApp('/workforce?tab=skills', server);
  await rowOf('Electrical work');
  await chooseAction(app.user, 'Electrical work', 'Edit');
  const dialog = within(await screen.findByRole('dialog', { name: 'Edit skill' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([
    { version: 2, isActive: true, name: 'Electrical work 2', workTypeIds: [INSPECTION.id], needsQualification: true },
  ]));
});

test('a skill can need a qualification', async () => {
  const route = `POST ${SKILLS}`;
  const server = workforce({ 'GET /me': may(...PLANNER, 'ManageCategories'), [route]: () => ELECTRICAL });
  const { user } = await openApp('/workforce?tab=skills', server);
  expect((await rowOf('Electrical work')).getByText('Needs a qualification')).toBeInTheDocument();
  expect((await rowOf('Forklift')).queryByText('Needs a qualification')).not.toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Add skill' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Add skill' }));
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), 'Lift');
  await user.click(dialog.getByRole('checkbox', { name: /^Needs a qualification/ }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ name: 'Lift', workTypeIds: [], needsQualification: true }]));
});

test('a site chooses how far the assistant assigns', async () => {
  const route = `PUT ${POLICY}`;
  const server = workforce({ [route]: () => undefined });
  const app = await openApp('/workforce?tab=assignment', server);
  expect(await screen.findByRole('radio', { name: /^Proposal/ })).toBeChecked();
  expect(screen.getByRole('button', { name: 'Save' })).toHaveAttribute('aria-disabled', 'true');
  await app.user.click(screen.getByRole('radio', { name: /^Automatic/ }));
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 9, mode: 'Automatic' }]));
});
