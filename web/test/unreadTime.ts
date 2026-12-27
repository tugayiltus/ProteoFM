import { screen } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect } from 'vitest';

/** Writes a text that is no time into the time half of a field, and leaves the field. */
export async function enterNoTime(user: UserEvent, time: HTMLElement) {
  await user.clear(time);
  await user.type(time, 'soon');
  await user.tab();
  expect(time).toHaveValue('soon');
  expect(time).toBeInvalid();
}

/** The form has looked at its fields and refused one. Only after that does an empty list of requests prove something. */
export async function expectUnreadRefused() {
  expect((await screen.findAllByText('Check this value.')).length).toBeGreaterThan(0);
}
