// @vitest-environment jsdom
import { screen, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account } from '../../../test/people';

type Permissions = ReturnType<typeof account>['permissions'];

async function tasksWith(...names: Permissions[number]['permission'][]) {
  const permissions = names.map((permission) => ({ permission, facilityIds: null }));
  await openApp('/', new FakeApi({ 'GET /me': account({ permissions }) }));
  const list = within(await screen.findByRole('list', { name: 'What you can do' }));
  return list.getAllByRole('link').map((link) => link.getAttribute('href'));
}

test('the first page leads to the daily work that the person may do', async () => {
  expect(await tasksWith('CreateRequests', 'ViewWorkOrders', 'ManageWorkOrders')).toEqual([
    '/portal/requests/new', '/portal/requests', '/field/my-jobs', '/operations/approvals', '/notifications',
  ]);
});

test('somebody without a right at work orders sees only the notifications', async () => {
  expect(await tasksWith()).toEqual(['/notifications']);
});
