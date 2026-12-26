import { useLayoutEffect, useRef, type ReactNode } from 'react';

interface Props { language: string; texts: readonly string[]; children: ReactNode }

/**
 * Marks the texts of a question with their language, so that a screen reader reads them with the right voice. The inputs of the
 * library take a label and a help text only as plain text, so they are marked after they are drawn. What the interface adds
 * itself, such as errors and buttons, keeps the language of the page.
 */
export function FormTexts({ language, texts, children }: Props) {
  const frame = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    for (const element of frame.current?.querySelectorAll<HTMLElement>('span, label') ?? []) {
      if (element.childElementCount === 0 && texts.includes(element.textContent)) {
        element.lang = language;
      }
    }
  });
  return <div ref={frame}>{children}</div>;
}
