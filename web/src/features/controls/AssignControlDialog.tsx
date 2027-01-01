import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId, type Entry } from '../assets/assets';
import { TechnicianPicker } from './InspectorField';
import { useRefreshChecks, useSendCheck, type LastControlItem } from './controls';

/** Gives a last control to somebody who did not do the work. */
export function AssignControlDialog({ item, onClose }: { item: LastControlItem; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshChecks();
  const send = useSendCheck();
  const { id, work, facilityId } = item;
  const [version] = useState(item.version);
  const [person, setPerson] = useState<Entry | null>(null);
  const form = useForm({
    initial: { assigneeId: '' },
    required: ['assigneeId'],
    submit: async ({ assigneeId }) => {
      const body = { version, assigneeId };
      await send([orgId, id, 'last-control', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/last-controls/{id}/assign', { params: { path: { orgId, id } }, body, headers }))
      ));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('checks.assign')}
      subtitle={`${work.number} ${work.title}`}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('checks.assign')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('checks.assignHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <TechnicianPicker
          label={t('checks.inspector')}
          site={facilityId}
          person={person}
          onChange={(next) => {
            setPerson(next);
            form.set('assigneeId', next?.id ?? '');
          }}
          status={form.field('assigneeId').status}
        />
      </form>
    </EditDialog>
  );
}
