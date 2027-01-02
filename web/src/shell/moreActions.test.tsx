// @vitest-environment jsdom
import { render, screen } from '@testing-library/react';
import { userEvent } from '@testing-library/user-event';
import type { ComponentProps } from 'react';
import { I18nextProvider } from 'react-i18next';
import { expect, test, vi } from 'vitest';
import { listOf } from '../../test/queries';
import { screenOf } from '../../test/screens';
import { startI18n } from '../i18n';
import { MoreActions } from './MoreActions';

const PHONE = 320;
const DESK = 1280;

async function open(props: ComponentProps<typeof MoreActions>) {
  const i18n = await startI18n('en');
  render(<I18nextProvider i18n={i18n}><MoreActions {...props} /></I18nextProvider>);
}
const show = (remove: () => void) => open({
  items: [{ label: 'Edit', href: '/edit', isButton: true }, false, { label: 'Remove', onClick: remove, isDestructive: true }, { label: 'All', href: '/all' }],
  menu: [{ label: 'Copy', href: '/copy' }, false],
});
const names = async () => {
  const trigger = screen.getByRole('button', { name: 'More actions' });
  await userEvent.click(trigger);
  return (await listOf(trigger).findAllByRole('menuitem', { hidden: true })).map(({ textContent }) => textContent);
};

test('with room the actions stand in the header, and only the rare ones in the menu', async () => {
  screenOf(DESK);
  await show(vi.fn());
  expect(screen.getByRole('link', { name: 'Edit' })).toHaveAttribute('href', '/edit');
  expect(screen.getByRole('link', { name: 'All' })).toHaveAttribute('href', '/all');
  expect(screen.getByRole('button', { name: 'Remove' })).toBeInTheDocument();
  expect(await names()).toEqual(['Copy']);
});

test('on a narrow screen everything beside the main button is one menu that still works', async () => {
  screenOf(PHONE);
  const remove = vi.fn();
  await show(remove);
  expect(screen.queryByRole('button', { name: 'Remove' })).toBeNull();
  expect(await names()).toEqual(['Edit', 'Remove', 'All', 'Copy']);
  await userEvent.click(screen.getByRole('menuitem', { name: 'Remove', hidden: true }));
  expect(remove).toHaveBeenCalledOnce();
});

test('a single action gets no menu, also on a narrow screen', async () => {
  screenOf(PHONE);
  await open({ items: [{ label: 'All', href: '/all' }] });
  expect(screen.getByRole('link', { name: 'All' })).toBeInTheDocument();
  expect(screen.queryByRole('button')).toBeNull();
});
