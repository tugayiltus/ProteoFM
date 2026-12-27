import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useRefreshFailureModes, type FailureModeItem } from './reliability';

/** The name of a new or an existing failure mode. */
export function FailureModeDialog({ mode, onClose }: { mode: FailureModeItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshFailureModes();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(mode);
  const form = useForm({
    initial: { name: start?.name ?? '' },
    required: ['name'],
    submit: async (values) => {
      const name = values.name.trim();
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/failure-modes/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, name } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/failure-modes', { params: { path: { orgId } }, body: { name } })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name }) : t('failureModes.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <TextInput {...form.field('name')} label={t('locations.name')} />
      </form>
    </EditDialog>
  );
}
