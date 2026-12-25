// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../test/fakeApi';
import { SETTINGS } from '../../test/files';
import { openApp } from '../../test/openApp';
import { administrator, NORTH } from '../../test/people';

test.each(['/profile', '/admin/organization'])('%s asks before changes get lost', async (path) => {
  const app = await openApp(path, new FakeApi({
    'GET /me': administrator(),
    'GET /profile': { displayName: 'Ada', email: 'ada@example.test', locale: null, timeZone: null, version: 1 },
    [`GET /orgs/${NORTH.id}/settings`]: () => SETTINGS,
    [`GET /orgs/${NORTH.id}/settings/setup-steps`]: () => [],
  }));

  await app.user.type(await screen.findByRole('textbox', { name: /^Name/ }), ' new');
  await app.user.click(within(screen.getByRole('navigation')).getByRole('link', { name: 'Overview' }));
  const question = await screen.findByRole('alertdialog', { name: 'Leave without saving?' });
  expect(app.address()).toBe(path);

  await app.user.click(within(question).getByRole('button', { name: 'Leave' }));
  await waitFor(() => expect(app.address()).toBe('/'));
});
