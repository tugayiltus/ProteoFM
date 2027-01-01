// @vitest-environment jsdom
import { createEvent, fireEvent, render, screen } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { DropZone } from './DropZone';

const OUTLINE = { outlineStyle: 'dashed' };

/** The environment of the tests has no drag events, so the place that is entered next is added by hand. */
function leave(place: HTMLElement, next: HTMLElement) {
  const event = createEvent.dragLeave(place);
  Object.defineProperty(event, 'relatedTarget', { value: next });
  fireEvent(place, event);
}

test('the place is marked while something is held over it, also over a card inside', () => {
  const onDrop = vi.fn();
  render(<DropZone onDrop={onDrop}><p>Card</p></DropZone>);
  const card = screen.getByText('Card');
  const place = card.parentElement as HTMLElement;
  expect(place).not.toHaveStyle(OUTLINE);
  fireEvent.dragOver(card);
  expect(place).toHaveStyle(OUTLINE);
  leave(place, card);
  expect(place).toHaveStyle(OUTLINE);
  leave(place, document.body);
  expect(place).not.toHaveStyle(OUTLINE);
  fireEvent.dragOver(card);
  fireEvent.drop(card);
  expect(onDrop).toHaveBeenCalledOnce();
  expect(place).not.toHaveStyle(OUTLINE);
});
