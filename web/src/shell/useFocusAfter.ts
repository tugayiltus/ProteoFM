import { useEffect, useLayoutEffect, useRef, type RefObject } from 'react';

type Target = RefObject<HTMLElement | null>;

/** A button that asks first, together with its question. */
interface Asking {
  parts: readonly (Element | null)[];
  /** Where the page wants the focus once the button is gone. */
  target?: Target;
}

/** A dialog whose button is gone leaves the focus on the part of the page around it: one without a role, or a whole region. Neither is a place to go on from. */
const PART_AROUND = ':is(div, td, tr, tbody)[tabindex="-1"]:is(:not([role]), [role="region"])';
const NO_TAB_STOP = '[tabindex="-1"]';
const OPEN_DIALOG = 'dialog[open][aria-modal="true"]';
const DIALOG_TITLE = 'h2[tabindex="-1"]';

const asking = new Set<Asking>();

/** The title that got the focus because no page had named a target yet. A target that is named a moment later still goes before it. */
let standIn: Element | null = null;

const isLost = (element: Element | null) => (
  element === null || element === document.body || element === standIn || element.matches(PART_AROUND)
);

/** The title of the page. While a dialog is open nothing behind it can take the focus, so then it is the title of the dialog. */
function findTitle() {
  const dialog = [...document.querySelectorAll(OPEN_DIALOG)].at(-1);
  return dialog ? dialog.querySelector<HTMLElement>(DIALOG_TITLE) : document.querySelector('h1');
}

const present = (target: Target | undefined) => (target?.current?.isConnected ? target.current : null);

const holdsFocus = ({ parts }: Asking) => parts.some((part) => part?.contains(document.activeElement));

function partsAround(element: Element | null | undefined) {
  const around: Element[] = [];
  for (let part = element?.parentElement; part; part = part.parentElement) {
    around.push(part);
  }
  return around;
}

/**
 * Moves the focus to the title of the page, or to the given element while it is there, when something has ended and the button that started it is gone.
 * When that element is gone as well, the title gets it. Without this a keyboard starts again at the top of the page, and a screen reader says nothing.
 */
export function useFocusAfter(isBusy: boolean, target?: Target) {
  const wasBusy = useRef(isBusy);
  useEffect(() => {
    const hasEnded = wasBusy.current && !isBusy;
    wasBusy.current = isBusy;
    if (!hasEnded) {
      return undefined;
    }
    // A dialog that closes gives the focus back to its button a moment later, and only while nothing else has taken it.
    const timer = setTimeout(() => {
      if (isLost(document.activeElement)) {
        (present(target) ?? findTitle())?.focus();
        return;
      }
      // The question is still open, or its button is still there. If the button goes later, the focus goes to this target.
      const holder = [...asking].find(holdsFocus);
      if (holder && target) {
        holder.target = target;
      }
    });
    return () => clearTimeout(timer);
  }, [isBusy, target]);
}

/**
 * Leads the focus on when a button that asks first goes away while the button or its question has the focus.
 * It does not matter whether the data was read again before the question closed or after it.
 */
export function useFocusAfterQuestion(button: RefObject<Element | null>, question: RefObject<Element | null>) {
  const around = useRef<Element[] | null>(null);
  const own = useRef<Asking | null>(null);
  // The focus is read before the button leaves the page: afterwards nobody can tell that it was there.
  useLayoutEffect(() => {
    const entry: Asking = { parts: [button.current, question.current] };
    own.current = entry;
    around.current = null;
    asking.add(entry);
    return () => {
      asking.delete(entry);
      around.current = holdsFocus(entry) ? partsAround(entry.parts[0]) : null;
    };
  }, [button, question]);
  // The dialog leads the focus to a neighbour of its lost button in the same step. This looks after it, and leaves a neighbour alone.
  useEffect(() => () => {
    const left = around.current;
    const target = own.current?.target;
    if (left === null) {
      return;
    }
    setTimeout(() => {
      const active = document.activeElement;
      if (!isLost(active) && !(active?.matches(NO_TAB_STOP) && left.includes(active))) {
        return;
      }
      const place = present(target) ?? findTitle();
      standIn = place === present(target) ? null : place;
      place?.focus();
    });
  }, []);
}
