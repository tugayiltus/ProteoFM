import { createEvent, fireEvent, screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect } from 'vitest';

/** The table row that has a cell with this text. */
export async function rowOf(name: string) {
  // The first cell names the row, after the box that chooses it. A row further down can show the same name as the place above it.
  const [text] = await screen.findAllByText(name, { selector: 'td:first-child *, td:first-child:has(input) + td *' });
  const row = text?.closest('tr');
  if (!row) {
    throw new Error(`No row for ${name}`);
  }

  return within(row);
}

/** One group of a page with settings or facts: its title, its help and its content. */
export async function groupOf(title: string) {
  const heading = await screen.findByRole('heading', { level: 2, name: title });
  const group = heading.parentElement?.parentElement;
  if (!group) {
    throw new Error(`No group with the title ${title}`);
  }

  return within(group);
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

/** Chooses an entry in a field that searches. A moment later the focus moves to the choice, and keys typed before that would be lost. */
export async function chooseEntry(user: UserEvent, field: HTMLElement, option: string) {
  await user.click(field);
  // A field of the page behind the dialog can offer the same entry.
  await user.click(await waitFor(() => {
    const list = document.getElementById(field.getAttribute('aria-controls') ?? '');
    return (list ? within(list) : screen).getByRole('option', { name: option, hidden: true });
  }));
  // The menu of a row can name the same entry, so the choice is the one of these buttons that has the focus.
  await waitFor(() => expect(screen.getAllByRole('button', { name: (name) => name.includes(option) })).toContain(document.activeElement));
}

/** The browser gives a drag its data store, jsdom has none. */
export function drag(source: HTMLElement, target: HTMLElement) {
  const dataTransfer = { setData: () => undefined };
  const start = createEvent.dragStart(source);
  Object.defineProperty(start, 'dataTransfer', { value: dataTransfer });
  fireEvent(source, start);
  fireEvent.dragOver(target);
  fireEvent.drop(target);
  fireEvent.dragEnd(source);
}

/** Types over what a date field shows. Enter ends the entry, so the field says whether it can read it. */
export async function typeOver(user: UserEvent, field: HTMLInputElement, text: string) {
  await user.type(field, `${text}{Enter}`, { initialSelectionStart: 0, initialSelectionEnd: field.value.length });
}

/** Types over a number and leaves the field. Enter in a number field would send the form around it as well. */
export async function typeOverAndLeave(user: UserEvent, field: HTMLInputElement, text: string) {
  await user.type(field, text, { initialSelectionStart: 0, initialSelectionEnd: field.value.length });
  await user.tab();
}

/** Opens a group of the side navigation that is folded. */
export async function openGroup(user: UserEvent, title: string) {
  await user.click(await screen.findByRole('button', { name: title, expanded: false }));
}

/** Loads what somebody else has saved. The dialog asks first, because that throws away what was typed. */
export async function loadCurrentVersion(user: UserEvent) {
  await user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  const question = within(await screen.findByRole('alertdialog', { name: 'Load the current version?' }));
  await user.click(question.getByRole('button', { name: 'Close and load' }));
}
