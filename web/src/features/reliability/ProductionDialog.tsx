import { NumberInput } from '@astryxdesign/core/NumberInput';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { clockTime, latestClearTime } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { refused, useWrongEntries } from '../maintenance/schedule';
import { SiteTimeInput } from './SiteTimeInput';
import { useSendReliability } from './reliability';
import { useSiteTimes } from './siteTimes';

const AMOUNTS = [
  { name: 'plannedMinutes', label: 'planned', isWhole: true },
  { name: 'produced', label: 'produced', isWhole: false },
  { name: 'good', label: 'good', isWhole: false },
  { name: 'idealPerHour', label: 'ideal', isWhole: false },
] as const;

/** An amount that nobody knows stays unknown. It never becomes zero. */
const amountOf = (text: string) => (text === '' ? null : Number(text));

/** What an asset made between two times. */
export function ProductionDialog({ assetId, assetName, timeZone, onClose }: {
  assetId: string; assetName: string; timeZone: string; onClose: () => void;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const { send, refresh } = useSendReliability();
  const [now] = useState(() => clockTime(latestClearTime(Date.now(), timeZone), timeZone));
  const times = useSiteTimes<'startedAt' | 'endedAt'>(timeZone);
  const wrong = useWrongEntries();
  const zone = t('workOrders.dueHelp', { zone: timeZone });
  const form = useForm({
    initial: { startedAt: now, endedAt: now, plannedMinutes: '', produced: '', good: '', idealPerHour: '', unit: '' },
    required: ['startedAt', 'endedAt', 'unit'],
    submit: async (values) => {
      const unread = wrong.names();
      if (unread.length > 0) {
        throw refused(Object.fromEntries(unread.map((name) => [name, ['invalid']])));
      }

      const { startedAt, endedAt } = times.read({ startedAt: values.startedAt, endedAt: values.endedAt });
      const body = {
        startedAt: startedAt ?? '', endedAt: endedAt ?? '', plannedMinutes: amountOf(values.plannedMinutes), produced: amountOf(values.produced),
        good: amountOf(values.good), idealPerHour: amountOf(values.idealPerHour), unit: values.unit.trim(),
      };
      await send([orgId, assetId, 'production', body], (headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{assetId}/production-records', {
        params: { path: { orgId, assetId } }, body, headers,
      })));
      onClose();
    },
  });
  const time = (name: 'startedAt' | 'endedAt') => (
    <SiteTimeInput label={t(`fieldWork.${name}`)} description={zone} input={form.field(name)} onEntry={(isWrong) => times.onEntry(name, isWrong)} />
  );
  return (
    <EditDialog
      title={t('production.add')}
      subtitle={assetName}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {time('startedAt')}
          {time('endedAt')}
          <TextInput {...form.field('unit')} label={t('production.unit')} description={t('production.unitHelp')} />
          <Text color="secondary">{t('production.emptyHelp')}</Text>
          {AMOUNTS.map(({ name, label, isWhole }) => {
            const { value, onChange, ...input } = form.field(name);
            return (
              <NumberInput
                key={name}
                {...input}
                label={t(`production.${label}`)}
                value={value === '' ? null : Number(value)}
                onChange={(next) => onChange(next?.toString() ?? '')}
                onEntryErrorChange={wrong.watch(name)}
                min={0}
                isIntegerOnly={isWhole}
                step={null}
                hasClear
              />
            );
          })}
        </VStack>
      </form>
    </EditDialog>
  );
}
