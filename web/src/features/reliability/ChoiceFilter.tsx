import { Selector } from '@astryxdesign/core/Selector';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';

interface Props<T extends string> {
  address: ReturnType<typeof useAddressFilter>;
  /** The name of the choice in the address. */
  name: string;
  label: string;
  /** What stands there without a choice. */
  any: string;
  all: readonly T[];
  nameOf: (value: T) => string;
}

/** A filter with a few fixed values. The choice stands in the address, and a value that nobody knows counts as none. */
export function ChoiceFilter<T extends string>({ address, name, label, any, all, nameOf }: Props<T>) {
  return (
    <Selector
      label={label}
      value={oneOf(all, address.text(name))}
      placeholder={any}
      options={all.map((value) => ({ value, label: nameOf(value) }))}
      onChange={(value) => address.change(name, value)}
      hasClear
    />
  );
}
