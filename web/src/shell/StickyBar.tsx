import { HStack } from '@astryxdesign/core/Stack';
import type { ReactNode, RefObject } from 'react';

/** The bar reaches over the padding of the page, so that nothing of the form shows below it. */
const LOWER_EDGE = 'calc(-1 * var(--spacing-4))';

/** The next step of a long form, which stays at the lower edge of the screen until the end of the form is reached. */
export function StickyBar({ bar, children }: { bar: RefObject<HTMLDivElement | null>; children: ReactNode }) {
  return (
    <HStack
      ref={bar} gap={3} wrap="wrap" vAlign="center" paddingBlock={3}
      style={{ position: 'sticky', bottom: LOWER_EDGE, background: 'var(--color-background-surface)' }}
    >
      {children}
    </HStack>
  );
}
