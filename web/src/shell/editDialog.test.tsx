// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler } from '../../test/fakeApi';
import { TREE } from '../../test/locations';
import { MEMBERS } from '../../test/members';
import { openApp } from '../../test/openApp';
import { account, NORTH } from '../../test/people';
import { chooseAction } from '../../test/queries';
import { ELECTRIC } from '../../test/teams';
import type { Permission } from '../api/session';

const ROOT = `/orgs/${NORTH.id}/departments`;
const SAVE = `PUT ${ROOT}/${ELECTRIC.id}`;
const CLOSING = 'Close without saving?';
const LOADING = 'Load the current version?';
const RIGHTS: Permission[] = ['ViewTeams', 'ManageTeams', 'ViewMembers'];

/** Opens the dialog of a department, as one of the many that are built on the shared one. */
async function edit(save: Handler = () => ELECTRIC) {
  let department = ELECTRIC;
  const server = new FakeApi({
    'GET /me': account({ permissions: RIGHTS.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
    [`GET ${ROOT}`]: () => ({ items: [department], total: 1 }),
    [SAVE]: save,
  });
  const app = await openApp('/admin/departments', server);
  const open = async () => {
    await chooseAction(app.user, department.name, 'Edit');
    return within(await screen.findByRole('dialog'));
  };
  const change = (name: string, version: number) => { department = { ...department, name, version }; };
  return { ...app, server, open, change, dialog: await open() };
}

const question = async (name: string) => within(await screen.findByRole('alertdialog', { name }));
const expectOpen = () => expect(screen.getByRole('dialog')).toBeInTheDocument();
const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test.each(['the button', 'Escape'])('%s closes a dialog without changes at once', async (way) => {
  const { user, dialog } = await edit();
  await (way === 'Escape' ? user.keyboard('{Escape}') : user.click(dialog.getByRole('button', { name: 'Cancel' })));
  await expectClosed();
  expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument();
});

test.each(['the button', 'Escape'])('%s asks before it drops what was typed', async (way) => {
  const { user, dialog, server } = await edit();
  const leave = () => (way === 'Escape' ? user.keyboard('{Escape}') : user.click(dialog.getByRole('button', { name: 'Cancel' })));
  const name = dialog.getByRole('textbox', { name: /^Name/ });
  await user.type(name, ' 2');

  await leave();
  await user.click((await question(CLOSING)).getByRole('button', { name: 'Keep editing' }));
  await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  expectOpen();
  expect(name).toHaveValue(`${ELECTRIC.name} 2`);

  name.focus();
  await leave();
  await user.click((await question(CLOSING)).getByRole('button', { name: 'Close without saving' }));
  await expectClosed();
  expect(server.sent(SAVE)).toEqual([]);
});

test('a dialog cannot be closed while its change is sent', async () => {
  let answer = () => {};
  const gate = new Promise<void>((resolve) => { answer = resolve; });
  const { user, dialog } = await edit(async () => {
    await gate;
    return problem(409, 'department.code_taken');
  });
  await user.type(dialog.getByRole('textbox', { name: /^Name/ }), ' 2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByRole('button', { name: 'Cancel' })).toHaveAttribute('aria-disabled', 'true'));
  await user.keyboard('{Escape}');
  expectOpen();

  answer();
  expect(await dialog.findByText('This code is already in use.')).toBeInTheDocument();
  expect(dialog.getByRole('button', { name: 'Cancel' })).not.toHaveAttribute('aria-disabled');
});

test('the current version is loaded only after a question, because what was typed is lost', async () => {
  const { user, dialog, open, change, server } = await edit(() => problem(409, 'version.conflict'));
  const name = dialog.getByRole('textbox', { name: /^Name/ });
  await user.type(name, ' 2');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  const reload = await dialog.findByRole('button', { name: 'Load the current version' });
  change('Power', ELECTRIC.version + 1);

  await user.click(reload);
  await user.click((await question(LOADING)).getByRole('button', { name: 'Keep editing' }));
  await waitFor(() => expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument());
  expect(name).toHaveValue(`${ELECTRIC.name} 2`);

  await user.click(reload);
  await user.click((await question(LOADING)).getByRole('button', { name: 'Close and load' }));
  await expectClosed();
  await screen.findByText('Power');
  const again = await open();
  await user.type(again.getByRole('textbox', { name: /^Name/ }), ' 3');
  await user.click(again.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(SAVE)).toMatchObject([
    { version: ELECTRIC.version, name: `${ELECTRIC.name} 2` },
    { version: ELECTRIC.version + 1, name: 'Power 3' },
  ]));
});
