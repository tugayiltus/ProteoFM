import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { NumberField } from '../parts/StockFields';
import { useNumbers } from '../parts/useNumbers';
import { useMoney } from '../purchasing/useMoney';
import { DayInput } from './DayInput';
import { DEPRECIATION_METHODS, DEPRECIATION_PERIODS, useAssetLife, type DepreciationScenario } from './assetEvents';
import { oneOf, type AssetDetails } from './assets';

type Step = DepreciationScenario['steps'][number];

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const DAYS_WIDTH = 200;
const AMOUNT_WIDTH = 140;

function Scenario({ scenario: { currency, today, netValue, steps, renewal } }: { scenario: DepreciationScenario }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const { money } = useMoney();
  const width = proportional(1, { minWidth: AMOUNT_WIDTH });
  return (
    <VStack gap={4}>
      <Text weight="semibold">{t('depreciation.today', { day: day(today), amount: money(netValue, currency) })}</Text>
      {renewal && (
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('depreciation.valueThen', { day: day(renewal.renewsOn) })}>{money(renewal.netValue, currency)}</MetadataListItem>
          <MetadataListItem label={t('depreciation.monthlyNow')}>
            {renewal.monthlyCostUntilThen === null ? t('depreciation.noFullMonth') : money(renewal.monthlyCostUntilThen, currency)}
          </MetadataListItem>
          <MetadataListItem label={t('depreciation.monthlyAfter')}>{money(renewal.monthlyCostAfter, currency)}</MetadataListItem>
        </MetadataList>
      )}
      <Table<Step & Record<string, unknown>>
        aria-label={t('depreciation.steps')}
        data={steps}
        idKey="number"
        columns={[
          {
            key: 'startsOn',
            header: t('depreciation.period'),
            width: proportional(2, { minWidth: DAYS_WIDTH }),
            renderCell: ({ startsOn, endsOn }) => <Text>{t('period.span', { from: day(startsOn), to: day(endsOn) })}</Text>,
          },
          { key: 'amount', header: t('depreciation.loss'), width, renderCell: ({ amount }) => <Text>{money(amount, currency)}</Text> },
          { key: 'netValue', header: t('depreciation.value'), width, renderCell: (step) => <Text>{money(step.netValue, currency)}</Text> },
        ]}
      />
    </VStack>
  );
}

/** What the asset is worth over time with the numbers of the person. It is a calculation for planning, no accounting, and nothing is stored. */
export function DepreciationForm({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const numbers = useNumbers();
  const { calculate } = useAssetLife(asset.id);
  // The answer belongs to the numbers it was asked with. After a change it is hidden, because it would answer another question.
  const [answer, setAnswer] = useState<{ asked: string; scenario: DepreciationScenario } | null>(null);
  const form = useForm({
    initial: {
      method: 'StraightLine', period: 'Year', cost: '', residual: '0', currency: '', months: '', startsOn: asset.installedOn ?? '',
      renewsOn: '', renewalPrice: '',
    },
    required: ({ renewsOn, renewalPrice }) => [
      'cost', 'residual', 'currency', 'months', 'startsOn', ...(renewsOn || renewalPrice ? ['renewsOn' as const, 'renewalPrice' as const] : []),
    ],
    submit: async (values) => {
      numbers.check(['cost', 'residual', 'months', 'renewalPrice']);
      numbers.check(['startsOn', 'renewsOn'], 'invalid');
      await numbers.explain(['residual', 'months', 'startsOn', 'renewsOn', 'renewalPrice'], async () => {
        const scenario = await calculate({
          method: oneOf(DEPRECIATION_METHODS, values.method) ?? 'StraightLine',
          period: oneOf(DEPRECIATION_PERIODS, values.period) ?? 'Year',
          cost: Number(values.cost),
          residual: Number(values.residual),
          currency: values.currency.trim().toUpperCase(),
          months: Number(values.months),
          startsOn: values.startsOn,
          ...(values.renewsOn && { renewsOn: values.renewsOn, renewalPrice: Number(values.renewalPrice) }),
        });
        setAnswer({ asked: JSON.stringify(values), scenario });
      }, 'invalid');
    },
  });
  // Nothing is stored here, so numbers with their answer on the page are no unsaved work.
  const isAnswered = answer?.asked === JSON.stringify(form.values);
  return (
    <SettingsGroup title={t('depreciation.title')} help={t('depreciation.help')}>
      <Banner status="info" title={t('depreciation.onlyPlan')} description={t('depreciation.onlyPlanHelp')} />
      <ProblemBanner error={form.error} />
      <form {...form.formProps}>
        <UnsavedChanges isUnsaved={form.isUnsaved && !isAnswered} />
        <VStack gap={4}>
          <NumberField label={t('depreciation.cost')} field={form.field('cost')} numbers={numbers} />
          <TextInput {...form.field('currency')} label={t('parts.currency')} description={t('parts.currencyHelp')} />
          <NumberField label={t('depreciation.residual')} description={t('depreciation.residualHelp')} field={form.field('residual')} numbers={numbers} />
          <NumberField
            label={t('depreciation.months')}
            description={t('depreciation.monthsHelp')}
            field={form.field('months')}
            numbers={numbers}
            isInteger
          />
          <DayInput label={t('depreciation.startsOn')} input={form.field('startsOn')} onEntryErrorChange={numbers.watch('startsOn')} />
          <Selector
            {...form.field('method')}
            label={t('depreciation.method')}
            options={DEPRECIATION_METHODS.map((value) => ({ value, label: t(`depreciation.methods.${value}`) }))}
          />
          <Selector
            {...form.field('period')}
            label={t('depreciation.each')}
            options={DEPRECIATION_PERIODS.map((value) => ({ value, label: t(`depreciation.periods.${value}`) }))}
          />
          <DayInput
            label={t('depreciation.renewsOn')}
            description={t('depreciation.renewsOnHelp')}
            input={form.field('renewsOn')}
            onEntryErrorChange={numbers.watch('renewsOn')}
          />
          <NumberField label={t('depreciation.renewalPrice')} field={form.field('renewalPrice')} numbers={numbers} />
          <HStack><Button type="submit" label={t('depreciation.calculate')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
      {isAnswered && <Scenario scenario={answer.scenario} />}
    </SettingsGroup>
  );
}
