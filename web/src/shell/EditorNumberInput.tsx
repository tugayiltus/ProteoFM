import { NumberInput, type NumberInputProps } from '@astryxdesign/core/NumberInput';
import { use, useId } from 'react';
import { UnreadEntries } from './unreadEntries';

/** A number field of an editor. It tells the editor when it holds a text that is no number, and takes that back when it goes away. */
export function EditorNumberInput(props: NumberInputProps) {
  const report = use(UnreadEntries);
  const id = useId();
  return <NumberInput {...props} onEntryErrorChange={(error) => report(id, error !== null)} />;
}
