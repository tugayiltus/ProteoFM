// @vitest-environment jsdom
import { render, screen } from '@testing-library/react';
import { userEvent } from '@testing-library/user-event';
import { expect, test, vi } from 'vitest';
import { listOf } from '../../test/queries';
import { screenOf } from '../../test/screens';
import { MoreActions } from './MoreActions';

const PHONE = 320;
const DESK = 1280;

const show = (remove: () => void) => render(
  <MoreActions
    items={[{ label: 'Edit', href: '/edit', isButton: true }, false, { label: 'Remove', onClick: remove, isDestructive: true }, { label: 'All', href: '/all' }]}
    menu={[{ label: 'Copy', href: '/copy' }, false]}
  />,
);
const names = async () => {
  const trigger = screen.getByRole('button', { name: 'More actions' });
  await userEvent.click(trigger);
  return (await listOf(trigger).findAllByRole('menuitem', { hidden: true })).map(({ textContent }) => textContent);
};

test('with room the actions stand in the header, and only the rare ones in the menu', async () => {
  screenOf(DESK);
  show(vi.fn());
  expect(screen.getByRole('link', { name: 'Edit' })).toHaveAttribute('href', '/edit');
  expect(screen.getByRole('link', { name: 'All' })).toHaveAttribute('href', '/all');
  expect(screen.getByRole('button', { name: 'Remove' })).toBeInTheDocument();
  expect(await names()).toEqual(['Copy']);
});

test('on a narrow screen everything beside the main button is one menu that still works', async () => {
  screenOf(PHONE);
  const remove = vi.fn();
  show(remove);
  expect(screen.queryByRole('button', { name: 'Remove' })).toBeNull();
  expect(await names()).toEqual(['Edit', 'Remove', 'All', 'Copy']);
  await userEvent.click(screen.getByRole('menuitem', { name: 'Remove', hidden: true }));
  expect(remove).toHaveBeenCalledOnce();
});

test('a single action gets no menu, also on a narrow screen', () => {
  screenOf(PHONE);
  render(<MoreActions items={[{ label: 'All', href: '/all' }]} />);
  expect(screen.getByRole('link', { name: 'All' })).toBeInTheDocument();
  expect(screen.queryByRole('button')).toBeNull();
});
