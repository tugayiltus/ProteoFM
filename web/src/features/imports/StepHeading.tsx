import { Heading } from '@astryxdesign/core/Heading';
import { useEffect, useRef } from 'react';

/** The title of a part that appears after an action. It takes the focus, so that a screen reader goes on there. */
export function StepHeading({ title }: { title: string }) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => heading.current?.focus(), []);
  return <Heading level={3} accessibilityLevel={2} ref={heading} tabIndex={-1}>{title}</Heading>;
}
