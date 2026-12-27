import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import type { Entry } from '../assets/assets';
import { PartPicker } from '../parts/StockFields';
import type { PartEntry } from '../parts/parts';
import { useNumbers } from '../parts/useNumbers';
import { PriceFields } from './PriceFields';
import { VendorPicker } from './VendorPicker';
import { PRICE_NUMBERS, PRICE_REQUIRED, priceOf } from './price';
import { OFFERS_ADDRESS, usePurchaseChanges } from './purchasing';
import { useLines } from './useLines';

const HEAD = { vendorId: '', reference: '', currency: '', validFrom: '', validUntil: '' };
/** The code of the vendor is what a later order says to it. */
const LINE_REQUIRED = ['partId', 'vendorCode', ...PRICE_REQUIRED];

/** An offer as the purchaser got it, for example in a letter. */
export default function NewOfferPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const { addOffer } = usePurchaseChanges();
  const numbers = useNumbers();
  const { lines, add, remove, send } = useLines(1);
  const [vendor, setVendor] = useState<Entry | null>(null);
  const [parts, setParts] = useState<Record<string, PartEntry | null>>({});
  // The button to take a line away goes with its line.
  const addButton = useRef<HTMLButtonElement>(null);
  const form = useForm<string>({
    initial: HEAD,
    required: ['vendorId', 'currency', 'validFrom', 'validUntil', ...lines.flatMap((line) => LINE_REQUIRED.map((name) => `${line}.${name}`))],
    submit: async (values) => {
      numbers.check(lines.flatMap((line) => PRICE_NUMBERS.map((name) => `${line}.${name}`)));
      numbers.check(['validFrom', 'validUntil'], 'invalid');
      const { vendorId = '', reference = '', currency = '', validFrom = '', validUntil = '' } = values;
      await send(() => addOffer({
        vendorId,
        reference: reference.trim() || null,
        currency: currency.trim().toUpperCase(),
        validFrom,
        validUntil,
        lines: lines.map((line) => ({ partId: values[`${line}.partId`] ?? '', price: priceOf(values, line) })),
      }));
      await navigate(OFFERS_ADDRESS, { replace: true });
    },
  });
  return (
    <Page title={t('purchases.addOffer')}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={form.error} />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('purchases.offer')}>
            <VendorPicker
              value={vendor}
              onChange={(next) => {
                setVendor(next);
                form.set('vendorId', next?.id ?? '');
              }}
              status={form.field('vendorId').status}
              isRequired
            />
            <TextInput {...form.field('reference')} label={t('purchases.reference')} description={t('purchases.referenceHelp')} />
            <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
            <DayInput label={t('purchases.validFrom')} input={form.field('validFrom')} onEntryErrorChange={numbers.watch('validFrom')} />
            <DayInput label={t('purchases.validUntil')} input={form.field('validUntil')} onEntryErrorChange={numbers.watch('validUntil')} />
          </SettingsGroup>
          <SettingsGroup title={t('purchases.prices')} help={t('purchases.pricesHelp')}>
            {lines.map((line, index) => {
              const part = parts[line] ?? null;
              const name = t('purchases.line', { number: index + 1 });
              return (
                <VStack key={line} gap={4} role="group" aria-label={name}>
                  <Text weight="semibold">{name}</Text>
                  <PartPicker
                    value={part}
                    onChange={(next) => {
                      setParts((now) => ({ ...now, [line]: next }));
                      form.set(`${line}.partId`, next?.id ?? '');
                    }}
                    status={form.field(`${line}.partId`).status}
                  />
                  <PriceFields form={form} line={line} numbers={numbers} units={part ? t(`parts.unitShort.${part.unit}`) : undefined} />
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
                </VStack>
              );
            })}
            <HStack><Button ref={addButton} label={t('purchases.addLine')} onClick={add} /></HStack>
          </SettingsGroup>
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </Page>
  );
}
