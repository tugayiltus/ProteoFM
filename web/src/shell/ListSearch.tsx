import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';

/** The search field of a list. It keeps the typed text itself, because the address follows a little later. */
export function ListSearch({ label, value, width, onChange }: { label: string; value: string; width?: number; onChange: (text: string) => void }) {
  const [text, setText] = useState(value);
  return (
    <TextInput
      type="search"
      label={label}
      value={text}
      onChange={(next) => {
        setText(next);
        onChange(next);
      }}
      startIcon="search"
      {...(width !== undefined && { width })}
      hasClear
    />
  );
}
