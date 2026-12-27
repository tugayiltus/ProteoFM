import { useLayoutEffect, useRef, type ReactNode } from 'react';
import type { ReadText } from './readPart';

interface Props { texts: readonly ReadText[]; children: ReactNode }

/**
 * Marks the texts of a question with their language, so that a screen reader reads them with the right voice. The inputs of the
 * library take a label and a help text only as plain text, so they are marked after they are drawn. What the interface adds
 * itself, such as errors and buttons, keeps the language of the page.
 */
export function FormTexts({ texts, children }: Props) {
  const frame = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    for (const element of frame.current?.querySelectorAll<HTMLElement>('span, label') ?? []) {
      const known = element.childElementCount === 0 && texts.find(({ text }) => text === element.textContent);
      if (known && known.lang) {
        element.lang = known.lang;
      } else if (known) {
        element.removeAttribute('lang');
      }
    }
  });
  return <div ref={frame}>{children}</div>;
}
