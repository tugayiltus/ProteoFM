// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi } from '../../test/fakeApi';
import { openApp } from '../../test/openApp';
import { account } from '../../test/people';

const signedIn = (locale: string) => {
  const person = account();
  return new FakeApi({ 'GET /me': { ...person, user: { ...person.user, locale } } });
};
const firstRow = () => within(screen.getAllByRole('row')[1] as HTMLElement);

test('the table sorts with the keyboard, starts again at page one, and writes dates in the language', async () => {
  const { user } = await openApp('/trial/table', signedIn('tr'), 'tr');
  expect(await screen.findByText('Task 001')).toBeInTheDocument();
  expect(firstRow().getByText('1 Oca 2026')).toBeInTheDocument();
  expect(screen.getAllByRole('row')).toHaveLength(21);

  await user.click(screen.getByRole('button', { name: /next|sonraki/i }));
  expect(await screen.findByText('Task 021')).toBeInTheDocument();

  const sort = within(screen.getByRole('columnheader', { name: /Task/ })).getByRole('button');
  sort.focus();
  await user.keyboard('{Enter}');
  await waitFor(() => expect(firstRow().getByText('Task 200')).toBeInTheDocument());
  expect(screen.getByRole('columnheader', { name: /Task/ })).toHaveAttribute('aria-sort', 'descending');
});

test('the form moves the focus to the first wrong field and keeps the chosen day', async () => {
  const { user } = await openApp('/trial/form', signedIn('de'), 'de');
  await user.click(await screen.findByRole('button', { name: 'Send' }));
  const title = screen.getByRole('textbox', { name: /^Title/ });
  await waitFor(() => expect(title).toHaveFocus());
  expect(title).toBeInvalid();

  await user.type(title, 'Filter');
  expect(title).toHaveValue('Filter');
  await user.click(screen.getByRole('button', { name: 'Send' }));
  await waitFor(() => expect(screen.getByLabelText(/^Due date/)).toHaveFocus());
  await user.type(screen.getByLabelText(/^Due date/), '31.12.2026{Enter}');
  await user.click(screen.getByRole('button', { name: 'Send' }));
  expect(await screen.findByText('Filter: 31.12.2026')).toBeInTheDocument();
});
