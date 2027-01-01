// @vitest-environment jsdom
import { Dialog, DialogHeader } from '@astryxdesign/core/Dialog';
import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useEffect, useRef, useState, type ReactNode } from 'react';
import { I18nextProvider } from 'react-i18next';
import { expect, test } from 'vitest';
import { createQueryClient } from '../api/queries';
import { startI18n } from '../i18n';
import { ConfirmButton } from './ConfirmButton';
import { useFocusAfter } from './useFocusAfter';

const FIRST = 'Remove the first';
const SECOND = 'Remove the second';
const DIALOG_WIDTH = 400;

/** Whether the data without the button arrives while the question is still open, or after it gave the focus back to its button. */
const ORDERS = ['before the question closes', 'after the question closed'] as const;

/** Shows a part of a page. Its button is gone as soon as `isGone` is true. */
async function open(Part: (props: { isGone: boolean; onConfirm: () => Promise<unknown> }) => ReactNode) {
  const page = { isAwaited: false, leave: () => {} };
  function Holder() {
    const [isGone, setIsGone] = useState(false);
    const onConfirm = async () => {
      page.leave = () => setIsGone(true);
      if (page.isAwaited) {
        setIsGone(true);
        // The question stays open until this ends, so the button is gone first.
        await new Promise(() => {});
      }
    };
    return <Part isGone={isGone} onConfirm={onConfirm} />;
  }
  const i18n = await startI18n('en');
  render(
    <I18nextProvider i18n={i18n}>
      <QueryClientProvider client={createQueryClient()}><Holder /></QueryClientProvider>
    </I18nextProvider>,
  );
  const user = userEvent.setup();
  const confirm = async (name: string) => {
    await user.click(screen.getByRole('button', { name }));
    await user.click(within(await screen.findByRole('alertdialog', { name })).getByRole('button', { name }));
  };
  const confirmAndStay = async (name: string) => {
    await confirm(name);
    await waitFor(() => expect(screen.getByRole('button', { name })).toHaveFocus());
  };
  return {
    user,
    confirmAndStay,
    takeAway: () => act(() => page.leave()),
    /** Confirms, and takes the button away in the given order. */
    confirmAndLose: async (name: string, order: (typeof ORDERS)[number]) => {
      page.isAwaited = order === 'before the question closes';
      if (page.isAwaited) {
        await confirm(name);
      } else {
        await confirmAndStay(name);
        act(() => page.leave());
      }
      await waitFor(() => expect(screen.queryByRole('button', { name })).not.toBeInTheDocument());
    },
  };
}

const title = () => screen.getByRole('heading', { level: 1 });

/** Lets every late move of the focus happen, so that a test can say that there was none. */
const settle = () => act(() => new Promise<void>((resolve) => { setTimeout(resolve, 50); }));

test('a button that stays gets the focus back', async () => {
  const { confirmAndStay } = await open(({ onConfirm }) => (
    <><h1 tabIndex={-1}>Page</h1><ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} /></>
  ));
  await confirmAndStay(FIRST);
  await settle();
  expect(screen.getByRole('button', { name: FIRST })).toHaveFocus();
});

test.each(ORDERS)('without a neighbour the title gets the focus when the button goes %s', async (order) => {
  const { confirmAndLose } = await open(({ isGone, onConfirm }) => (
    <>
      <h1 tabIndex={-1}>Page</h1>
      <ul>{!isGone && <li><ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} /></li>}</ul>
    </>
  ));
  await confirmAndLose(FIRST, order);
  await waitFor(() => expect(title()).toHaveFocus());
});

test('the button of the next row keeps the focus that the question gave it', async () => {
  const { confirmAndLose } = await open(({ isGone, onConfirm }) => (
    <>
      <h1 tabIndex={-1}>Page</h1>
      <ul>
        {!isGone && <li><ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} /></li>}
        <li><ConfirmButton label={SECOND} question="Sure?" onConfirm={onConfirm} /></li>
      </ul>
    </>
  ));
  await confirmAndLose(FIRST, 'before the question closes');
  await waitFor(() => expect(screen.getByRole('button', { name: SECOND })).toHaveFocus());
  await settle();
  expect(screen.getByRole('button', { name: SECOND })).toHaveFocus();
});

function WithTarget({ isGone, onConfirm, hasTarget }: { isGone: boolean; onConfirm: () => Promise<unknown>; hasTarget: boolean }) {
  const target = useRef<HTMLHeadingElement>(null);
  useFocusAfter(!isGone, target);
  return (
    <>
      <h1 tabIndex={-1}>Page</h1>
      {(hasTarget || !isGone) && <h2 tabIndex={-1} ref={target}>Entries</h2>}
      <ul>{!isGone && <li><ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} /></li>}</ul>
    </>
  );
}

test.each(ORDERS)('the target of the page goes before the title when the button goes %s', async (order) => {
  const { confirmAndLose } = await open((props) => <WithTarget {...props} hasTarget />);
  await confirmAndLose(FIRST, order);
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Entries' })).toHaveFocus());
});

test.each(ORDERS)('a target that is gone as well leaves the focus to the title when the button goes %s', async (order) => {
  const { confirmAndLose } = await open((props) => <WithTarget {...props} hasTarget={false} />);
  await confirmAndLose(FIRST, order);
  await waitFor(() => expect(title()).toHaveFocus());
});

function EarlyEnd({ isGone, onConfirm }: { isGone: boolean; onConfirm: () => Promise<unknown> }) {
  const [isBusy, setIsBusy] = useState(false);
  const target = useRef<HTMLHeadingElement>(null);
  useFocusAfter(isBusy, target);
  const send = async () => {
    setIsBusy(true);
    await new Promise((resolve) => { setTimeout(resolve, 10); });
    setIsBusy(false);
    // The page looks for the focus now, while the question is still open.
    await new Promise((resolve) => { setTimeout(resolve, 50); });
    await onConfirm();
  };
  return (
    <>
      <h1 tabIndex={-1}>Page</h1>
      <h2 tabIndex={-1} ref={target}>Entries</h2>
      {!isGone && <ConfirmButton label={FIRST} question="Sure?" onConfirm={send} />}
    </>
  );
}

test('the target counts too when the page stopped waiting before the question closed', async () => {
  const { confirmAndLose } = await open(EarlyEnd);
  await confirmAndLose(FIRST, 'after the question closed');
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Entries' })).toHaveFocus());
});

test.each(ORDERS)('an open dialog around the button keeps the focus when the button goes %s', async (order) => {
  const { confirmAndLose } = await open(({ isGone, onConfirm }) => (
    <>
      <h1 tabIndex={-1}>Page</h1>
      <Dialog isOpen onOpenChange={() => {}} width={DIALOG_WIDTH}>
        <DialogHeader title="Entry" />
        {!isGone && <ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} />}
      </Dialog>
    </>
  ));
  await confirmAndLose(FIRST, order);
  await waitFor(() => expect(screen.getByRole('heading', { name: 'Entry' })).toHaveFocus());
});

function NextPage() {
  const field = useRef<HTMLInputElement>(null);
  useEffect(() => field.current?.focus(), []);
  return <><h1 tabIndex={-1}>Next page</h1><input ref={field} aria-label="Name" /></>;
}

test.each(ORDERS)('a page that follows keeps the focus it chose when the button goes %s', async (order) => {
  const { confirmAndLose } = await open(({ isGone, onConfirm }) => (isGone ? <NextPage /> : (
    <><h1 tabIndex={-1}>Page</h1><ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} /></>
  )));
  await confirmAndLose(FIRST, order);
  await settle();
  expect(screen.getByRole('textbox', { name: 'Name' })).toHaveFocus();
});

test('a person who has gone on keeps the focus when the button goes', async () => {
  const { user, confirmAndStay, takeAway } = await open(({ isGone, onConfirm }) => (
    <>
      <h1 tabIndex={-1}>Page</h1>
      <input aria-label="Name" />
      {!isGone && <ConfirmButton label={FIRST} question="Sure?" onConfirm={onConfirm} />}
    </>
  ));
  await confirmAndStay(FIRST);
  await user.click(screen.getByRole('textbox', { name: 'Name' }));
  takeAway();
  await settle();
  expect(screen.getByRole('textbox', { name: 'Name' })).toHaveFocus();
});

test('the body of a table is no place to go on from: the focus goes to the target of the page', async () => {
  const rows = { body: null as HTMLElement | null };
  function Page({ isBusy }: { isBusy: boolean }) {
    const next = useRef<HTMLButtonElement>(null);
    useFocusAfter(isBusy, next);
    return (
      <table>
        <tbody ref={(body) => { rows.body = body; }} tabIndex={-1}>
          <tr><td><button ref={next} type="button">{SECOND}</button></td></tr>
        </tbody>
      </table>
    );
  }
  const { rerender } = render(<Page isBusy />);
  act(() => rows.body?.focus());
  rerender(<Page isBusy={false} />);
  await waitFor(() => expect(screen.getByRole('button', { name: SECOND })).toHaveFocus());
});
