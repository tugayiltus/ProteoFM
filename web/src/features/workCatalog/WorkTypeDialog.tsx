import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useRefreshWorkTypes, type WorkTypeItem } from './workCatalog';

/** The name of a new type or of one that the organization added. */
export function WorkTypeDialog({ type, onClose }: { type: WorkTypeItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshWorkTypes();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(type);
  const form = useForm({
    initial: { name: start?.name ?? '' },
    required: ['name'],
    submit: async (values) => {
      const body = { name: values.name.trim() };
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/work-types/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...body } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/work-types', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name ?? '' }) : t('workTypes.add')}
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
