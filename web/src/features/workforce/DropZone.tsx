import { VStack } from '@astryxdesign/core/Stack';
import { useState, type ReactNode } from 'react';

const TARGET = { outlineWidth: 2, outlineStyle: 'dashed', outlineColor: 'var(--color-accent)' } as const;

/** A place of the schedule that takes what somebody drags to it. It is marked while something is held over it. */
export function DropZone({ onDrop, children }: { onDrop: () => void; children: ReactNode }) {
  const [isOver, setIsOver] = useState(false);
  return (
    <VStack
      gap={2}
      {...(isOver && { style: TARGET })}
      onDragOver={(event) => {
        event.preventDefault();
        setIsOver(true);
      }}
      onDragLeave={(event) => {
        // The step from the place to a card inside it is no way out.
        if (!(event.relatedTarget instanceof Node && event.currentTarget.contains(event.relatedTarget))) {
          setIsOver(false);
        }
      }}
      onDrop={(event) => {
        event.preventDefault();
        setIsOver(false);
        onDrop();
      }}
    >
      {children}
    </VStack>
  );
}
