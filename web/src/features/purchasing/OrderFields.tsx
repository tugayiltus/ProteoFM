import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import type { Form } from '../../shell/useForm';
import type { PartEntry } from '../parts/parts';
import type { Numbers } from '../parts/useNumbers';
import { OrderLineFields } from './OrderLineFields';
import type { OrderLine } from './purchasing';
import type { useLines } from './useLines';

/** The part of an order that a new version can change. */
export function OrderFields({ form, numbers, lines: { lines, add, remove }, facilityId, vendorId, parts, before = [] }: {
  form: Form<string>; numbers: Numbers; lines: ReturnType<typeof useLines>; facilityId: string; vendorId: string;
  /** The parts of the first lines. */
  parts: readonly PartEntry[]; before?: readonly OrderLine[];
}) {
  const { t } = useTranslation();
  // The button to take a line away goes with its line.
  const addButton = useRef<HTMLButtonElement>(null);
  return (
    <>
      <SettingsGroup title={t('purchases.lines')} help={t('purchases.linesHelp')}>
        {lines.map((line, index) => {
          const start = Number(line.slice('line'.length));
          return (
            <OrderLineFields
              key={line}
              form={form}
              line={line}
              number={index + 1}
              numbers={numbers}
              facilityId={facilityId}
              vendorId={vendorId}
              first={parts[start] ?? null}
              before={before[start]}
            >
              {lines.length > 1 && (
                <HStack>
                  <Button
                    label={t('purchases.removeLine', { number: index + 1 })}
                    onClick={() => {
                      remove(line);
                      addButton.current?.focus();
                    }}
                  />
                </HStack>
              )}
            </OrderLineFields>
          );
        })}
        <HStack><Button ref={addButton} label={t('purchases.addLine')} onClick={add} /></HStack>
      </SettingsGroup>
      <SettingsGroup title={t('purchases.terms')}>
        <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
        <TextArea {...form.field('deliveryAddress')} label={t('purchases.deliveryAddress')} />
        <TextArea {...form.field('invoiceAddress')} label={t('purchases.invoiceAddress')} />
        <TextArea {...form.field('note')} label={t('purchases.vendorNote')} description={t('purchases.vendorNoteHelp')} />
      </SettingsGroup>
    </>
  );
}
