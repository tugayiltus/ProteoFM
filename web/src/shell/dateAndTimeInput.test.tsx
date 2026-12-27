// @vitest-environment jsdom
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { expect, test, vi } from 'vitest';
import { enterNoTime } from '../../test/unreadTime';
import { DateAndTimeInput } from './DateAndTimeInput';

const NINE = '2027-01-04T09:00';

function open(initial = NINE, hasFault = false) {
  const report = vi.fn<(error: object | null) => void>();
  const change = vi.fn<(value: string) => void>();
  function Field() {
    const [value, setValue] = useState(initial);
    return (
      <DateAndTimeInput
        label="Start"
        value={value}
        onChange={(next) => {
          change(next);
          setValue(next);
        }}
        onEntryErrorChange={report}
        hasClear
        {...(hasFault && { status: { type: 'error', message: 'Too early.' } })}
      />
    );
  }

  const view = render(<Field />);
  const user = userEvent.setup();
  const date = screen.getByRole<HTMLInputElement>('combobox', { name: /^Start/ });
  return {
    ...view, change, user, date, time: screen.getByRole('textbox', { name: /^Start/ }),
    /** Writes over the date. An emptied date would take the time with it. */
    replaceDate: (text: string) => user.type(date, text, { initialSelectionStart: 0, initialSelectionEnd: date.value.length }),
    expectUnread: () => waitFor(() => expect(report).toHaveBeenLastCalledWith(expect.anything())),
    expectRead: () => waitFor(() => expect(report).toHaveBeenLastCalledWith(null)),
    expectNeverUnread: () => expect(report).not.toHaveBeenCalledWith(expect.anything()),
  };
}

test('a time that cannot be read is told, until a time stands there again', async () => {
  const { user, time, change, expectUnread, expectRead } = open();
  await enterNoTime(user, time);
  await expectUnread();
  expect(change).not.toHaveBeenCalled();
  await user.clear(time);
  await user.type(time, '10:15 AM');
  await user.tab();
  await expectRead();
  expect(change).toHaveBeenLastCalledWith('2027-01-04T10:15');
});

test('the time of before, written again, is no wrong text any more', async () => {
  const { user, time, expectUnread, expectRead } = open();
  await enterNoTime(user, time);
  await expectUnread();
  await user.clear(time);
  await user.type(time, '9:00 AM');
  await user.tab();
  await expectRead();
});

test('a date that cannot be read is told, until a date stands there again', async () => {
  const { change, replaceDate, expectUnread, expectRead } = open();
  await replaceDate('someday{Enter}');
  await expectUnread();
  await replaceDate('2027-01-05{Enter}');
  await expectRead();
  expect(change).toHaveBeenLastCalledWith('2027-01-05T09:00');
});

test('a corrected date does not hide a time that cannot be read', async () => {
  const { user, date, time, replaceDate, expectUnread } = open();
  await enterNoTime(user, time);
  await replaceDate('2027-01-05{Enter}');
  await waitFor(() => expect(date).toBeValid());
  expect(time).toHaveValue('soon');
  await expectUnread();
});

test('the button that empties the field takes the wrong time with it', async () => {
  const { user, time, change, expectUnread, expectRead } = open();
  await enterNoTime(user, time);
  await expectUnread();
  await user.click(screen.getByRole('button', { name: 'Clear Start' }));
  await expectRead();
  expect(change).toHaveBeenLastCalledWith('');
  expect(time).toHaveValue('');
});

test('without a date the time is told too', async () => {
  const { user, time, expectUnread } = open('');
  await enterNoTime(user, time);
  await expectUnread();
});

test('a fault of the form marks both halves, but a time that can be read stays read', async () => {
  const { user, time, change, expectNeverUnread, expectRead } = open(NINE, true);
  expect(time).toBeInvalid();
  expectNeverUnread();
  await user.clear(time);
  await user.type(time, '10:15 AM');
  await user.tab();
  await waitFor(() => expect(change).toHaveBeenLastCalledWith('2027-01-04T10:15'));
  await waitFor(() => expect(time).toHaveDisplayValue(/^10:15/));
  // Half of a time, on the way to a whole one, cannot be read. It must not be saved either, so only the end counts.
  await expectRead();
});

test('a time that cannot be read is told beside a fault of the form, and no longer when the field goes away', async () => {
  const { user, time, unmount, expectUnread, expectRead } = open(NINE, true);
  await enterNoTime(user, time);
  await expectUnread();
  unmount();
  await expectRead();
});
