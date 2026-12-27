import { VStack } from '@astryxdesign/core/Stack';
import type { ReactNode } from 'react';

/** A place of the schedule that takes what somebody drags to it. */
export function DropZone({ onDrop, children }: { onDrop: () => void; children: ReactNode }) {
  return (
    <VStack
      gap={2}
      onDragOver={(event) => event.preventDefault()}
      onDrop={(event) => {
        event.preventDefault();
        onDrop();
      }}
    >
      {children}
    </VStack>
  );
}
