import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import type { Form } from '../../shell/useForm';
import { COST_KINDS } from '../costs/costs';
import { NumberField } from '../parts/StockFields';
import type { Numbers } from '../parts/useNumbers';
import { SiteSelector } from '../purchasing/SiteSelector';
import type { useLines } from '../purchasing/useLines';
import { MONTHS, useMonthName } from './annual';

/** What a plan consists of: an amount for each site and kind of cost, for one month or for the whole year. */
export function PlanLineFields({ form, numbers, lines: { lines, add, remove } }: {
  form: Form<string>; numbers: Numbers; lines: ReturnType<typeof useLines>;
}) {
  const { t } = useTranslation();
  const monthName = useMonthName();
  // The button to take a line away goes with its line.
  const addButton = useRef<HTMLButtonElement>(null);
  return (
    <SettingsGroup title={t('annualBudgets.lines')} help={t('annualBudgets.linesHelp')}>
      {lines.map((line, index) => (
        <VStack key={line} gap={4} role="group" aria-label={t('purchases.line', { number: index + 1 })}>
          <Text weight="semibold">{t('purchases.line', { number: index + 1 })}</Text>
          <SiteSelector permissions={['ManageCosts']} field={form.field(`${line}.facilityId`)} />
          <Selector
            {...form.field(`${line}.kind`)}
            label={t('costs.kind')}
            placeholder={t('common.choose')}
            options={COST_KINDS.map((kind) => ({ value: kind, label: t(`costs.kinds.${kind}`) }))}
          />
          <NumberField label={t('costs.amount')} field={form.field(`${line}.amount`)} numbers={numbers} />
          <Month field={form.field(`${line}.month`)} label={t('annualBudgets.month')} placeholder={t('annualBudgets.wholeYear')} name={monthName} />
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
      ))}
      <HStack><Button ref={addButton} label={t('purchases.addLine')} onClick={add} /></HStack>
    </SettingsGroup>
  );
}

function Month({ field: { value, onChange, ...field }, label, placeholder, name }: {
  field: ReturnType<Form<string>['field']>; label: string; placeholder: string; name: (month: number) => string;
}) {
  return (
    <Selector
      {...field}
      label={label}
      placeholder={placeholder}
      value={value || null}
      onChange={(next) => onChange(next ?? '')}
      options={MONTHS.map((month) => ({ value: month.toString(), label: name(month) }))}
      hasClear
    />
  );
}
