import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useEndAlarm, type MachineAlarmItem } from './machines';

/** Ends an alarm whose end the machine never reports. The downtime and the work stay as they are. */
export function EndAlarmDialog({ alarm, onClose }: { alarm: MachineAlarmItem; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { end, refresh } = useEndAlarm(alarm.id);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await end({ version: alarm.version, reason: reason.trim() });
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('machines.endAlarm')}
      subtitle={`${alarm.code}, ${alarm.device}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('machines.endAlarm')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('machines.endAlarmHelp')}</Text>
          <TextArea {...form.field('reason')} label={t('measurements.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
