import { screen, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';

/** The table row that has a cell with this text. */
export async function rowOf(name: string) {
  // The first cell names the row. A row further down can show the same name as the place above it.
  const [text] = await screen.findAllByText(name, { selector: 'td:first-child *' });
  const row = text?.closest('tr');
  if (!row) {
    throw new Error(`No row for ${name}`);
  }

  return within(row);
}

/** Every selector has a list of its own, also while it is closed. */
export function listOf(selector: HTMLElement) {
  const list = document.getElementById(selector.getAttribute('aria-controls') ?? '');
  if (!list) {
    throw new Error('This selector has no list');
  }

  return within(list);
}

/** Chooses an action in the menu of a table row. */
export async function chooseAction(user: UserEvent, name: string, action: string) {
  const trigger = (await rowOf(name)).getByRole('button', { name: `Actions for ${name}` });
  await user.click(trigger);
  // jsdom knows no popover, so the open menu still counts as hidden.
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
}
