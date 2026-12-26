import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { ToggleButton } from '@astryxdesign/core/ToggleButton';
import { useId, type ReactNode } from 'react';

interface Props<T extends string> {
  label: string;
  value: T;
  options: readonly { value: T; label: string; icon?: ReactNode }[];
  onChange: (value: T) => void;
}

/** One of a few choices, always visible. The buttons go on in the next row where a segmented control would be cut off. */
export function Choices<T extends string>({ label, value, options, onChange }: Props<T>) {
  const id = useId();
  return (
    <VStack gap={1}>
      <Text id={id} color="secondary">{label}</Text>
      <HStack gap={2} wrap="wrap" role="group" aria-labelledby={id}>
        {options.map((option) => (
          <ToggleButton
            key={option.value}
            label={option.label}
            icon={option.icon}
            isPressed={option.value === value}
            onPressedChange={() => onChange(option.value)}
          />
        ))}
      </HStack>
    </VStack>
  );
}
