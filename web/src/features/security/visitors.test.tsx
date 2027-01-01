// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { LEFT_VISITOR, onSecurity, PRESENT_VISITOR, VISITORS } from '../../../test/security';
import type { Permission } from '../../api/session';

const LIST = `GET ${VISITORS}`;
const CREATE = `POST ${VISITORS}`;
const LEAVE = `POST ${VISITORS}/${PRESENT_VISITOR.id}/leave`;
const REMOVE = `DELETE ${VISITORS}/${LEFT_VISITOR.id}`;
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });

const server = (more: Record<string, Handler | Reply> = {}) => onSecurity(new FakeApi({
  'GET /me': may('ManageVisitors'),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);

test('a visitor is signed in with a name and a host and nothing else', async () => {
  const api = server();
  const { user } = await openApp(`/security/visitors?site=${SITE.id}`, api);
  await user.click(await screen.findByRole('button', { name: 'Sign a visitor in' }));
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getAllByRole('textbox')).toHaveLength(1);
  await user.type(dialog.getByRole('textbox', { name: /^Name of the visitor/ }), ' Kim Vogel ');
  const host = dialog.getByRole('button', { name: /^Host/ });
  await user.click(host);
  // A host does not have to handle incidents.
  await user.click(await listOf(host).findByRole('option', { name: 'Bora Kaya', hidden: true }));
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Kim Vogel')).toBeInTheDocument();
  expect(api.sent(CREATE)).toEqual([{ facilityId: SITE.id, name: 'Kim Vogel', hostUserId: expect.any(String) as unknown }]);
});

test('a visitor leaves once, and the row then shows the time', async () => {
  const api = server();
  const { user } = await openApp('/security/visitors?presence=present', api);
  await rowOf(PRESENT_VISITOR.name);
  expect(Object.fromEntries(new URLSearchParams(api.asked(LIST)[0]))).toMatchObject({ present: 'true' });
  const departure = `Record departure: ${PRESENT_VISITOR.name}`;
  await user.click(screen.getByRole('button', { name: departure }));
  const question = within(await screen.findByRole('alertdialog', { name: departure }));
  expect(question.getByText('The present time is recorded as the end of the visit. This cannot be undone.')).toBeInTheDocument();
  expect(api.calls.filter(({ route }) => route === LEAVE)).toHaveLength(0);
  await user.click(question.getByRole('button', { name: departure }));
  await waitFor(() => expect(screen.queryByRole('button', { name: /^Record departure: / })).not.toBeInTheDocument());
  expect(api.calls.filter(({ route }) => route === LEAVE)).toHaveLength(1);
});

test('only somebody who handles personal data deletes a visit before its time, after a question', async () => {
  const api = server({ 'GET /me': may('ManageVisitors', 'ManagePersonalData') });
  const { user } = await openApp('/security/visitors', api);
  await user.click(await screen.findByRole('button', { name: `Delete ${LEFT_VISITOR.name}` }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(api.calls.some(({ route }) => route === REMOVE)).toBe(false);
  await user.click(question.getByRole('button', { name: `Delete ${LEFT_VISITOR.name}` }));
  await waitFor(() => expect(screen.queryByText(LEFT_VISITOR.name)).not.toBeInTheDocument());
  expect(screen.getByText(PRESENT_VISITOR.name)).toBeInTheDocument();
});

test('the gate sees when a record is deleted and cannot delete it itself', async () => {
  await openApp('/security/visitors', server());
  await rowOf(PRESENT_VISITOR.name);
  expect(screen.getByRole('columnheader', { name: 'Deleted at' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: /^Delete / })).not.toBeInTheDocument();
});
