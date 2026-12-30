import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { Form } from '../../shell/useForm';
import { NumberField, PartPicker } from '../parts/StockFields';
import type { Numbers } from '../parts/useNumbers';
import { useFocusAfterRemoval } from '../procedures/useFocusAfterRemoval';
import { isTwice, NO_PART, numberName, type PartNumber, type TemplatePart } from './templateParts';

type Status = ReturnType<Form<string>['field']>['status'];
export type TemplatePartRefusals = Readonly<Record<PartNumber | 'needsSerial', Status>>;

/** The parts that new work gets from its template. */
export function TemplatePartFields({ parts, onChange, numbers, status, refusals }: {
  parts: readonly TemplatePart[]; onChange: (next: TemplatePart[]) => void; numbers: Numbers;
  /** A refusal of the list counts for the line that is empty or stands twice. */
  status: Status; refusals: TemplatePartRefusals;
}) {
  const { t } = useTranslation();
  const { partOf, addButton, onRemoved } = useFocusAfterRemoval();
  const missing = { type: 'error' as const, message: t('fieldError.required') };
  const isAnyEmpty = parts.some(({ part, quantity }) => part === null || quantity === '');
  const isAnyTwice = parts.some((one) => isTwice(parts, one));
  const isWrong = {
    quantity: ({ quantity }: TemplatePart) => Number(quantity) <= 0 || !Number.isInteger(Number(quantity)),
    spareQuantity: ({ spareQuantity }: TemplatePart) => Number(spareQuantity) < 0 || !Number.isInteger(Number(spareQuantity)),
  };
  const pickerStatus = (one: TemplatePart): Status => {
    if (status === undefined || (isAnyEmpty && one.part !== null)) return undefined;
    if (isAnyEmpty) return missing;
    return !isAnyTwice || isTwice(parts, one) ? status : undefined;
  };
  const numberStatus = (one: TemplatePart, name: PartNumber): Status => {
    if (status && name === 'quantity' && one.quantity === '') return missing;
    // Where no line looks wrong, each of them can be the one that is meant.
    return !parts.some(isWrong[name]) || isWrong[name](one) ? refusals[name] : undefined;
  };
  const change = (key: string, next: Partial<TemplatePart>) => onChange(parts.map((one) => (one.key === key ? { ...one, ...next } : one)));
  const numberField = (one: TemplatePart, name: PartNumber, isRequired: boolean) => {
    const shown = numberStatus(one, name);
    return {
      htmlName: numberName(one.key, name), value: one[name], onChange: (value: string) => change(one.key, { [name]: value }), isRequired,
      ...(shown && { status: shown }),
    };
  };
  return (
    <VStack gap={4} role="group" aria-label={t('parts.title')}>
      <Text type="label">{t('parts.title')}</Text>
      {parts.map((one, index) => (
        <VStack key={one.key} gap={2} role="group" aria-label={t('templateMaterials.part', { number: index + 1 })}>
          <PartPicker
            value={one.part}
            onChange={(part) => change(one.key, { part, isArchived: false })}
            status={pickerStatus(one)}
          />
          {one.isArchived && <Text color="secondary">{t('templateMaterials.archivedPart')}</Text>}
          <NumberField
            label={t('stock.quantity')}
            field={numberField(one, 'quantity', true)}
            numbers={numbers}
            units={one.part ? t(`parts.unitShort.${one.part.unit}`) : undefined}
          />
          <NumberField
            label={t('templateMaterials.spare')}
            description={t('templateMaterials.spareHelp')}
            field={numberField(one, 'spareQuantity', false)}
            numbers={numbers}
            units={one.part ? t(`parts.unitShort.${one.part.unit}`) : undefined}
          />
          <CheckboxInput
            label={t('templateMaterials.needsSerial')}
            value={one.needsSerial}
            onChange={(needsSerial) => change(one.key, { needsSerial })}
            {...(one.needsSerial && refusals.needsSerial && {
              status: { type: 'error' as const, message: t('templateMaterials.needsSerialRefused') },
            })}
          />
          <HStack>
            <Button
              ref={partOf(one.key)}
              label={t('templateMaterials.remove', { number: index + 1 })}
              variant="ghost"
              onClick={() => {
                onRemoved(parts.map(({ key }) => key), index);
                onChange(parts.filter(({ key }) => key !== one.key));
              }}
            />
          </HStack>
        </VStack>
      ))}
      <HStack>
        <Button
          ref={addButton}
          label={t('templateMaterials.add')}
          onClick={() => onChange([...parts, { key: crypto.randomUUID(), ...NO_PART }])}
        />
      </HStack>
    </VStack>
  );
}
