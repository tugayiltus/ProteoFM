// @vitest-environment jsdom
import { fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter } from 'react-router';
import { beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { startI18n } from '../../i18n';
import { PhotoMarks } from './PhotoMarks';
import type { LineMark, Mark, TextMark } from './marks';
import { openPhoto } from './pictures';

vi.mock('./pictures', async (original) => ({ ...await original<object>(), openPhoto: vi.fn() }));

const FRAME = new DOMRect(0, 0, 200, 100);
const PHOTO = new File(['photo'], 'pump.jpg', { type: 'image/jpeg' });

beforeEach(() => {
  // jsdom has no layout, reads no pictures and catches no pointer.
  vi.spyOn(Element.prototype, 'getBoundingClientRect').mockReturnValue(FRAME);
  vi.mocked(openPhoto).mockResolvedValue({ address: 'data:,', picture: new Image(), width: 2000, height: 1000 });
  Object.defineProperty(Element.prototype, 'setPointerCapture', { configurable: true, value: () => undefined });
});

async function open(initialMarks?: readonly Mark[]) {
  const onChange = vi.fn<(marks: readonly Mark[]) => void>();
  const router = createMemoryRouter([{
    path: '*', element: <PhotoMarks photo={PHOTO} name="pump.jpg" onChange={onChange} {...(initialMarks && { initialMarks })} />,
  }]);
  render(<App router={router} i18n={await startI18n('en')} />);
  await screen.findByRole('img', { name: 'Photo pump.jpg' });
  return { user: userEvent.setup(), marks: () => onChange.mock.lastCall?.[0] ?? [], onChange };
}

const button = (name: string) => screen.getByRole('button', { name });
const surface = () => screen.getByTestId('photo-surface');
const finger = { pointerId: 1, pointerType: 'touch', isPrimary: true, button: 0 };

function drag(from: [number, number], to: [number, number]) {
  fireEvent.pointerDown(surface(), { ...finger, clientX: from[0], clientY: from[1] });
  fireEvent.pointerMove(surface(), { ...finger, clientX: to[0], clientY: to[1] });
  fireEvent.pointerUp(surface(), { ...finger, clientX: to[0], clientY: to[1] });
}

test('a finger draws an arrow in the chosen color, and the list says where it is', async () => {
  const { user, marks } = await open();
  await user.click(button('Arrow'));
  await user.click(button('Blue'));
  drag([20, 10], [180, 90]);

  expect(marks()).toEqual([{ id: 1, kind: 'arrow', color: 'blue', from: { x: 0.1, y: 0.1 }, to: { x: 0.9, y: 0.9 } }]);
  expect(screen.getByText('Arrow 1')).toBeInTheDocument();
  expect(screen.getByText('Blue, from top left to bottom right')).toBeInTheDocument();
});

test('a slip, a lost finger and a second finger draw nothing', async () => {
  const { user, onChange } = await open();
  await user.click(button('Line'));
  drag([20, 10], [21, 10]);

  fireEvent.pointerDown(surface(), { ...finger, clientX: 20, clientY: 10 });
  fireEvent.pointerCancel(surface(), finger);
  fireEvent.pointerUp(surface(), { ...finger, clientX: 180, clientY: 90 });

  fireEvent.pointerDown(surface(), { ...finger, clientX: 20, clientY: 10 });
  fireEvent.pointerDown(surface(), { ...finger, pointerId: 2, isPrimary: false, clientX: 100, clientY: 50 });
  fireEvent.pointerUp(surface(), { ...finger, clientX: 180, clientY: 90 });
  expect(onChange).not.toHaveBeenCalled();
});

test('without a tool a finger only scrolls the page', async () => {
  const { user, onChange } = await open();
  drag([20, 10], [180, 90]);
  expect(onChange).not.toHaveBeenCalled();
  expect(surface().style.touchAction).toBe('auto');
  await user.click(button('Arrow'));
  expect(surface().style.touchAction).toBe('pinch-zoom');
});

test('the keyboard adds an arrow, moves it and its end, takes the steps back and deletes it', async () => {
  const { user, marks } = await open();
  button('Arrow').focus();
  await user.keyboard('{Enter}');
  button('Place in the middle').focus();
  await user.keyboard('{Enter}');
  await waitFor(() => expect(button('Move: Arrow 1')).toHaveFocus());
  expect(button('Move: Arrow 1')).toHaveAttribute('aria-pressed', 'true');

  await user.keyboard('{ArrowRight}{ArrowRight}{ArrowUp}');
  const whole = marks()[0] as LineMark;
  expect(whole.from.x).toBeCloseTo(0.29);
  expect(whole.to.y).toBeCloseTo(0.48);

  button('End').focus();
  await user.keyboard('{Enter}{ArrowDown}');
  const bent = marks()[0] as LineMark;
  expect(bent.to.y).toBeCloseTo(0.5);
  expect(bent.from).toEqual(whole.from);

  await user.click(button('Undo'));
  expect(marks()).toEqual([whole]);
  await user.click(button('Undo'));
  expect((marks()[0] as LineMark).from).toEqual({ x: 0.25, y: 0.5 });
  await user.click(button('Redo'));
  expect(marks()).toEqual([whole]);

  button('Delete: Arrow 1').focus();
  await user.keyboard('{Enter}');
  expect(marks()).toEqual([]);
  expect(button('Undo')).toHaveFocus();
  expect(screen.getByText('There are no marks yet.')).toBeInTheDocument();
  await user.keyboard('{Enter}');
  expect(marks()).toEqual([whole]);
});

test('the buttons move a mark for people who do not drag, and a screen reader hears its new place', async () => {
  const { user, marks } = await open([{ id: 4, kind: 'text', color: 'white', at: { x: 0.5, y: 0.5 }, words: 'Leak' }]);
  await user.click(button('Move: Text 1'));
  await user.click(button('Left'));
  expect((marks()[0] as TextMark).at.x).toBeCloseTo(0.48);
  expect(await screen.findByText('48% from the left, 50% from the top')).toBeInTheDocument();
  expect(screen.queryByRole('group', { name: 'What moves' })).not.toBeInTheDocument();
});

test('a text needs words, and lies where the photo is tapped', async () => {
  const { user, marks, onChange } = await open();
  await user.click(button('Text'));
  await user.click(button('Place in the middle'));
  expect(await screen.findByText('Write the text first.')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /Text on the photo/ })).toBeInvalid();
  expect(onChange).not.toHaveBeenCalled();

  await user.type(screen.getByRole('textbox', { name: /Text on the photo/ }), 'Oil here');
  drag([100, 50], [100, 50]);
  expect(marks()).toEqual([{ id: 1, kind: 'text', color: 'red', at: { x: 0.5, y: 0.5 }, words: 'Oil here' }]);
  expect(screen.getByText('Red, middle: Oil here')).toBeInTheDocument();
  expect(screen.getByRole('textbox', { name: /Text on the photo/ })).not.toBeInvalid();
});

test('the marks that were kept before are shown, and only the right one is deleted', async () => {
  const kept: Mark[] = [
    { id: 2, kind: 'line', color: 'yellow', from: { x: 0, y: 0 }, to: { x: 1, y: 1 } },
    { id: 9, kind: 'text', color: 'white', at: { x: 0.5, y: 0.5 }, words: 'Leak' },
  ];
  const { user, marks } = await open(kept);
  expect(within(screen.getByRole('group', { name: 'Marks on the photo' })).getAllByRole('listitem')).toHaveLength(2);
  await user.click(button('Delete: Line 1'));
  expect(marks()).toEqual([kept[1]]);
});

test('a file that is no photo says so', async () => {
  vi.mocked(openPhoto).mockRejectedValue(new Error('no picture'));
  const log = vi.spyOn(console, 'error').mockImplementation(() => undefined);
  const router = createMemoryRouter([{ path: '*', element: <PhotoMarks photo={PHOTO} name="pump.jpg" onChange={vi.fn()} /> }]);
  render(<App router={router} i18n={await startI18n('en')} />);
  expect(await screen.findByText('This browser cannot show the photo. The original file is unchanged.')).toBeInTheDocument();
  expect(log).toHaveBeenCalled();
});
