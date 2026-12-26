// @vitest-environment jsdom
import { fireEvent, render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter } from 'react-router';
import { beforeEach, expect, test, vi } from 'vitest';
import { App } from '../../App';
import { startI18n } from '../../i18n';
import { SignatureField, type Signature } from './SignatureField';

const DECLARATION = 'I have checked every point.';

beforeEach(() => {
  // jsdom has no layout and catches no pointer.
  vi.spyOn(Element.prototype, 'getBoundingClientRect').mockReturnValue(new DOMRect(0, 0, 200, 80));
  Object.defineProperty(Element.prototype, 'setPointerCapture', { configurable: true, value: () => undefined });
});

async function open() {
  const onChange = vi.fn<(signature: Signature | null) => void>();
  const router = createMemoryRouter([{ path: '*', element: <SignatureField declaration={DECLARATION} onChange={onChange} /> }]);
  render(<App router={router} i18n={await startI18n('en')} />);
  await screen.findByText(DECLARATION);
  return { user: userEvent.setup(), signature: () => onChange.mock.lastCall?.[0] };
}

const button = (name: string) => screen.getByRole('button', { name });
const field = () => screen.getByRole('img', { name: /^Signature field/ });

function draw(...points: [number, number][]) {
  const at = ([clientX, clientY]: [number, number]) => ({ pointerId: 1, pointerType: 'pen', isPrimary: true, button: 0, clientX, clientY });
  const [first = [0, 0], ...others] = points;
  fireEvent.pointerDown(field(), at(first));
  others.forEach((point) => fireEvent.pointerMove(field(), at(point)));
  fireEvent.pointerUp(field(), at(others.at(-1) ?? first));
}

test('the declaration stands above the field, and nothing claims a qualified signature', async () => {
  await open();
  expect(screen.getByRole('group', { name: 'Signature' })).toHaveAccessibleDescription(DECLARATION);
  expect(screen.getByText('This is not a qualified electronic signature.')).toBeInTheDocument();
  expect(field()).toHaveAccessibleName('Signature field, empty');
});

test('a dot does not count, a drawing does, and undo and clear take it back', async () => {
  const { user, signature } = await open();
  draw([100, 40]);
  expect(signature()).toBeNull();
  expect(screen.getByText('This is too short for a signature.')).toBeInTheDocument();

  draw([20, 40], [100, 20], [180, 60]);
  expect(signature()).toMatchObject({ kind: 'drawn', strokes: [[{ x: 0.5, y: 0.5 }], [{ x: 0.1, y: 0.5 }, { x: 0.5, y: 0.25 }, { x: 0.9, y: 0.75 }]] });
  expect(screen.queryByText('This is too short for a signature.')).not.toBeInTheDocument();
  expect(field()).toHaveAccessibleName('Signature field with a drawing');

  await user.click(button('Undo'));
  expect(signature()).toBeNull();
  draw([20, 40], [180, 60]);
  await user.click(button('Clear'));
  expect(signature()).toBeNull();
  expect(field()).toHaveAccessibleName('Signature field, empty');
  await user.click(button('Undo'));
  expect(signature()).toMatchObject({ kind: 'drawn' });
});

test('a second finger and a lost pen draw nothing', async () => {
  const { signature } = await open();
  const finger = { pointerId: 1, pointerType: 'touch', isPrimary: true, button: 0, clientX: 10, clientY: 10 };
  fireEvent.pointerDown(field(), finger);
  fireEvent.pointerMove(field(), { ...finger, clientX: 190 });
  fireEvent.pointerDown(field(), { ...finger, pointerId: 2, isPrimary: false });
  fireEvent.pointerUp(field(), finger);
  fireEvent.pointerDown(field(), finger);
  fireEvent.pointerCancel(field(), finger);
  fireEvent.pointerUp(field(), finger);
  expect(signature()).toBeUndefined();
});

test('the keyboard signs with the full name, and the drawing is not lost on the way', async () => {
  const { user, signature } = await open();
  draw([20, 40], [180, 60]);
  button('Type the name').focus();
  await user.keyboard('{Enter}');
  expect(signature()).toBeNull();
  await user.type(screen.getByRole('textbox', { name: 'Full name' }), ' Ece Kaya ');
  expect(signature()).toEqual({ kind: 'typed', name: 'Ece Kaya' });
  await user.click(button('Draw'));
  expect(signature()).toMatchObject({ kind: 'drawn' });
});
