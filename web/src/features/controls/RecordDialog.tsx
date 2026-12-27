import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { oneOf, useOrgId } from '../assets/assets';
import { refused, useWrongEntries } from '../maintenance/schedule';
import { OUTCOMES, useRefreshChecks, useSendCheck, type ControlPlanItem } from './controls';

/** Records what a control found. Nobody can change a record later, and the dialog says so. */
export function RecordDialog({ plan: { id, title, version: shownVersion }, onClose }: { plan: ControlPlanItem; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshChecks();
  const send = useSendCheck();
  const [version] = useState(shownVersion);
  const wrong = useWrongEntries();
  const form = useForm({
    initial: { performedOn: '', outcome: '', note: '' },
    required: ['performedOn', 'outcome'],
    submit: async ({ performedOn, outcome: chosen, note }) => {
      const outcome = oneOf(OUTCOMES, chosen);
      if (wrong.names().length > 0 || !outcome) {
        throw refused({ [outcome ? 'performedOn' : 'outcome']: ['invalid'] });
      }

      const body = { version, performedOn, outcome, note: note.trim() || null };
      await send([orgId, id, 'control-record', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/controls/{id}/records', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('checks.record')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('checks.recordHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <DayInput
            label={t('checks.performedOn')}
            description={t('checks.siteDay')}
            input={form.field('performedOn')}
            onEntryErrorChange={wrong.watch('performedOn')}
          />
          <Selector
            {...form.field('outcome')}
            label={t('inspections.result')}
            placeholder={t('common.choose')}
            options={OUTCOMES.map((value) => ({ value, label: t(`checks.outcome.${value}`) }))}
          />
          <TextArea {...form.field('note')} label={t('checks.note')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
