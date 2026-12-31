import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { oneOf } from '../assets/assets';
import { NumberField, TimeField } from '../meters/MeterInputs';
import { useAmounts } from '../meters/useAmounts';
import { useMeterFields } from '../meters/useMeterFields';
import { QUALITIES, useChannelChanges, type ChannelItem, type NewSample, type SampleResult } from './channels';

const CELL_WIDTH = 150;

interface Checked extends Record<string, unknown> { id: string; sample: NewSample; result: SampleResult | undefined }

/** What would happen with each value, in words. */
function Outcomes({ checked }: { checked: Checked[] }) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const { dateTime } = useDates();
  return (
    <Table<Checked>
      aria-label={t('channels.outcome')}
      idKey="id"
      data={checked}
      columns={[
        {
          key: 'value', header: t('channels.example'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ sample }) => (
            <VStack gap={0}>
              <Text>{amount(sample.value, sample.unit)}</Text>
              <Text type="supporting" color="secondary">{`${sample.channel}, ${dateTime(sample.observedAt)}`}</Text>
            </VStack>
          ),
        },
        {
          key: 'outcome', header: t('channels.outcome'), width: proportional(2, { minWidth: CELL_WIDTH }),
          renderCell: ({ result }) => result && (
            <VStack gap={0}>
              <Text>{t(`channels.outcomes.${result.outcome}`)}</Text>
              {result.reason && <Text type="supporting" color="secondary">{t(`channels.reasons.${result.reason}`)}</Text>}
            </VStack>
          ),
        },
        {
          key: 'meterValue', header: t('channels.atMeter'), width: proportional(1, { minWidth: CELL_WIDTH }),
          renderCell: ({ result }) => (
            <Text>{typeof result?.meterValue === 'number' && result.meterUnit ? amount(result.meterValue, result.meterUnit) : t('channels.noAmount')}</Text>
          ),
        },
      ]}
    />
  );
}

/** Tries values before the source sends any. Nothing is stored. */
export function SampleCheck({ channel }: { channel: ChannelItem }) {
  const { t } = useTranslation();
  const fields = useMeterFields();
  const { check } = useChannelChanges(channel.id);
  const [checked, setChecked] = useState<Checked[]>([]);
  const checkButton = useRef<HTMLButtonElement>(null);
  // The button to start again goes away with the outcomes.
  useFocusAfter(checked.length > 0, checkButton);
  const form = useForm({
    initial: { channel: channel.key ?? '', observedAt: fields.now, value: '', unit: channel.unit, quality: 'Good' },
    required: ['channel', 'observedAt', 'value', 'unit', 'quality'],
    submit: async (values) => {
      fields.check(['value', 'observedAt']);
      // The values so far go along, because a value can repeat or contradict one of them.
      const samples = [...checked.map(({ sample }) => sample), {
        channel: values.channel.trim(),
        observedAt: fields.instantFrom('observedAt', values.observedAt),
        value: Number(values.value),
        unit: values.unit.trim(),
        quality: oneOf(QUALITIES, values.quality) ?? 'Good',
      }];
      const { items } = await check(samples);
      setChecked(samples.map((sample, index) => ({ id: index.toString(), sample, result: items.find((item) => item.index === index) })));
    },
  });
  return (
    <VStack gap={3}>
      <Heading level={2}>{t('channels.check')}</Heading>
      <Text>{t('channels.checkHelp')}</Text>
      <ProblemBanner error={form.error} />
      <form {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('channel')} label={t('channels.key')} />
          <NumberField name="value" label={t('meters.value')} field={form.field('value')} fields={fields} />
          <TextInput {...form.field('unit')} label={t('meters.unit')} />
          <TimeField name="observedAt" label={t('channels.measuredAt')} field={form.field('observedAt')} fields={fields} />
          <Selector
            {...form.field('quality')}
            label={t('channels.quality')}
            options={QUALITIES.map((value) => ({ value, label: t(`channels.qualities.${value}`) }))}
          />
          <HStack gap={2} wrap="wrap">
            <Button ref={checkButton} type="submit" label={t('channels.checkValue')} isLoading={form.isPending} />
            {checked.length > 0 && <Button label={t('channels.startAgain')} variant="ghost" onClick={() => setChecked([])} />}
          </HStack>
        </VStack>
      </form>
      {checked.length > 0 && (
        <>
          <Banner status="info" title={t('channels.nothingStored')} />
          <Outcomes checked={checked} />
        </>
      )}
    </VStack>
  );
}
