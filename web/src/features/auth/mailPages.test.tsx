// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';

const USER = '0199b3a0-0000-7000-8000-0000000000a1';
const LINK = `#organization=north&user=${USER}&token=a%2Bb%3D`;

test('a link for a new password is asked for without telling whether the account exists', async () => {
  const server = new FakeApi({ 'POST /auth/password/forgot': () => undefined });
  const { user } = await openApp('/forgot-password', server);
  await user.type(await screen.findByRole('textbox', { name: /Organization/ }), 'north');
  await user.type(screen.getByRole('textbox', { name: /Email address/ }), 'ada@north.test');
  await user.click(screen.getByRole('button', { name: 'Send the link' }));

  expect(await screen.findByText(/^If this account exists/)).toBeInTheDocument();
  expect(server.sent('POST /auth/password/forgot')).toEqual([{ organization: 'north', email: 'ada@north.test' }]);
  expect(screen.getByRole('link', { name: 'Back to sign-in' })).toHaveAttribute('href', '/sign-in');
});

test('the link of the mail sets a new password', async () => {
  const server = new FakeApi({ 'POST /auth/password/reset': () => undefined });
  const { user } = await openApp(`/reset-password${LINK}`, server);
  await user.type(await screen.findByLabelText(/^New password/), 'a new long password');
  await user.click(screen.getByRole('button', { name: 'Save the new password' }));

  expect(await screen.findByText('Your new password is saved. You can sign in now.')).toBeInTheDocument();
  expect(server.sent('POST /auth/password/reset')).toEqual([
    { organization: 'north', userId: USER, token: 'a+b=', newPassword: 'a new long password' },
  ]);
  expect(screen.getByRole('link', { name: 'Back to sign-in' })).toHaveAttribute('href', '/sign-in?organization=north');
});

test('a weak new password is explained at its field', async () => {
  const server = new FakeApi({
    'POST /auth/password/reset': problem(422, 'validation.failed', { errors: { newPassword: ['too_simple'] } }),
  });
  const { user } = await openApp(`/reset-password${LINK}`, server);
  const field = await screen.findByLabelText(/^New password/);
  await user.type(field, 'aaaaaaaaaaaaaaa');
  await user.click(screen.getByRole('button', { name: 'Save the new password' }));

  await waitFor(() => expect(field).toHaveAccessibleDescription(/Use more different characters\./));
});

test('an incomplete link leads to a new one', async () => {
  await openApp('/reset-password#organization=north', new FakeApi());
  expect(await screen.findByText(/^This link is not complete\./)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Ask for a new link' })).toHaveAttribute('href', '/forgot-password');
});

test('the email address is confirmed only after a click, so that a mail scanner does not do it', async () => {
  const server = new FakeApi({ 'POST /auth/email/confirm': () => undefined });
  const { user } = await openApp(`/verify-email${LINK}`, server);
  const confirm = await screen.findByRole('button', { name: 'Confirm' });
  expect(server.sent('POST /auth/email/confirm')).toHaveLength(0);
  await user.click(confirm);

  expect(await screen.findByText('Your email address is confirmed. You can sign in now.')).toBeInTheDocument();
  expect(server.sent('POST /auth/email/confirm')).toEqual([{ organization: 'north', userId: USER, token: 'a+b=' }]);
});

test('an old confirmation link is refused, and a new one can be asked for', async () => {
  const server = new FakeApi({
    'POST /auth/email/confirm': problem(400, 'auth.token_invalid'),
    'POST /auth/email/request-confirmation': () => undefined,
  });
  const app = await openApp(`/verify-email${LINK}`, server);
  await app.user.click(await screen.findByRole('button', { name: 'Confirm' }));
  await expectAlert('link');

  await app.user.click(screen.getByRole('link', { name: 'Send a new link' }));
  await app.user.type(await screen.findByRole('textbox', { name: /Organization/ }), 'north');
  await app.user.type(screen.getByRole('textbox', { name: /Email address/ }), 'ada@north.test');
  await app.user.click(screen.getByRole('button', { name: 'Send a new link' }));

  expect(await screen.findByText(/^If this account exists/)).toBeInTheDocument();
  expect(server.sent('POST /auth/email/request-confirmation')).toEqual([{ organization: 'north', email: 'ada@north.test' }]);
});
