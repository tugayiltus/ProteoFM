import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useForm } from '../../shell/useForm';
import { isClockTime, onlyInstantOf } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { numberInput, refused, useWrongEntries } from '../maintenance/schedule';
import { AssetChoice, type Target } from './AssetChoice';
import { useRefreshChecks, useSendCheck } from './controls';

/** Records a measurement. The server decides whether it lies inside the tolerance, so the dialog does not say so before. */
export function CalibrationDialog({ target: known, onClose }: { target?: Target | undefined; onClose: () => void }) {
  const { t } = useTranslation();
  const { timeZone } = useDates();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshChecks();
  const send = useSendCheck();
  const [target, setTarget] = useState<Target>(known ?? { site: '', asset: null });
  const wrong = useWrongEntries();
  const form = useForm({
    initial: { assetId: target.asset?.id ?? '', name: '', unit: '', referenceValue: '', tolerance: '', measuredValue: '', measuredAt: '', note: '' },
    required: ['assetId', 'name', 'unit', 'referenceValue', 'tolerance', 'measuredValue', 'measuredAt'],
    submit: async (values) => {
      const names = wrong.names();
      const measuredAt = onlyInstantOf(values.measuredAt, timeZone);
      if (names.length > 0 || measuredAt === null) {
        throw refused({ ...(measuredAt === null && { measuredAt: ['clock_change'] }), ...Object.fromEntries(names.map((name) => [name, ['invalid']])) });
      }

      const body = {
        assetId: values.assetId, name: values.name.trim(), referenceValue: Number(values.referenceValue), tolerance: Number(values.tolerance),
        measuredValue: Number(values.measuredValue), unit: values.unit.trim(), measuredAt, note: values.note.trim() || null,
      };
      await send([orgId, 'calibration', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/calibrations', { params: { path: { orgId } }, body, headers }))
      ));
      onClose();
    },
  });
  const { field, set } = form;
  const number = (name: 'referenceValue' | 'tolerance' | 'measuredValue') => ({
    ...numberInput({ field, set, watch: wrong.watch, name }), isIntegerOnly: false, step: null,
  });
  const { value: time, status: timeStatus } = field('measuredAt');
  return (
    <EditDialog
      title={t('checks.newMeasurement')}
      {...(known?.asset && { subtitle: known.asset.label })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('checks.measurementHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!known && (
            <AssetChoice
              value={target}
              onChange={(next) => {
                setTarget(next);
                set('assetId', next.asset?.id ?? '');
              }}
              permission="ViewWorkOrders"
              status={field('assetId').status}
            />
          )}
          <TextInput {...field('name')} label={t('checks.measurementName')} description={t('checks.measurementNameHelp')} />
          <TextInput {...field('unit')} label={t('checks.measurementUnit')} />
          <NumberInput {...number('referenceValue')} label={t('checks.referenceValue')} />
          <NumberInput {...number('tolerance')} label={t('checks.tolerance')} description={t('checks.toleranceHelp')} />
          <NumberInput {...number('measuredValue')} label={t('checks.measuredValue')} />
          <DateTimeInput
            label={t('checks.measuredAt')}
            description={t('checks.measuredAtHelp', { zone: timeZone })}
            value={isClockTime(time) ? time : undefined}
            onChange={(next) => set('measuredAt', next ?? '')}
            onEntryErrorChange={wrong.watch('measuredAt')}
            isRequired
            hasClear
            {...(timeStatus && { status: timeStatus })}
          />
          <TextArea {...field('note')} label={t('checks.note')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
