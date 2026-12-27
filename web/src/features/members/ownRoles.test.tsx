// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { BORA, CEM } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { OLD_ROLE, READER, workflowAnswers } from '../../../test/workflows';

const SAVE = `PUT /orgs/${NORTH.id}/members/${BORA.id}/role-profiles`;
const person = (facilityIds: string[] | null) => account({
  permissions: (['ViewMembers', 'AssignRoles', 'ViewLocations'] as const).map((permission) => ({ permission, facilityIds })),
});

const server = (more: Record<string, Handler | Reply> = {}, who = person(null)) => new FakeApi({
  'GET /me': who,
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: [BORA, { ...CEM, ownRoles: [{ name: READER.name, facilityId: SITE.id }] }], total: 2 }),
  ...workflowAnswers(),
  ...more,
});

async function openDialog(api: FakeApi) {
  const app = await openApp('/admin/roles', api);
  await app.user.click(await (await rowOf(BORA.displayName)).findByRole('button', { name: `Own roles of ${BORA.displayName}` }));
  await screen.findByRole('group', { name: READER.name });
  return { ...app, dialog: within(screen.getByRole('dialog', { name: `Own roles of ${BORA.displayName}` })) };
}

test('a member with nothing but an own role is not without a role', async () => {
  await openApp('/admin/members', server());
  const row = await rowOf(CEM.displayName);
  expect(await row.findByText(`${READER.name}: ${SITE.name}`)).toBeInTheDocument();
  expect(row.queryByText('No role')).toBeNull();
});

test('an own role is given for a further site, and a role out of use is not offered', async () => {
  const api = server({ [SAVE]: () => BORA });
  const { user, dialog } = await openDialog(api);
  expect(dialog.queryByRole('group', { name: OLD_ROLE.name })).toBeNull();
  const sites = dialog.getByRole('combobox', { name: /^Site/ });
  await user.click(sites);
  await user.click(await listOf(sites).findByRole('option', { name: OTHER_SITE.name, hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save', hidden: true }));
  await waitFor(() => expect(api.sent(SAVE)).toEqual([{
    version: BORA.version,
    grants: [{ profileId: READER.id, facilityId: SITE.id }, { profileId: READER.id, facilityId: OTHER_SITE.id }],
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
});

test('the whole organization takes the place of the sites, and a refusal keeps the choice', async () => {
  const api = server({ [SAVE]: () => problem(403, 'role.not_held') });
  const { user, dialog } = await openDialog(api);
  const everywhere = dialog.getByRole('checkbox', { name: 'Whole organization' });
  await user.click(everywhere);
  expect(dialog.queryByRole('combobox')).toBeNull();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('You can only give permissions that you have yourself in the same place.');
  expect(everywhere).toBeChecked();
  expect(api.sent(SAVE)).toEqual([{ version: BORA.version, grants: [{ profileId: READER.id, facilityId: null }] }]);
});

test('somebody who gives roles in one site only is not offered the whole organization', async () => {
  const { dialog } = await openDialog(server({}, person([SITE.id])));
  expect(dialog.queryByRole('checkbox', { name: 'Whole organization' })).toBeNull();
});
