import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PRIORITIES, useRefreshRequestCategories, type RequestCategoryItem, type WorkPriority } from './workCatalog';

/** The name and the priority of a new or an existing request category. */
export function RequestCategoryDialog({ category, onClose }: { category: RequestCategoryItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshRequestCategories();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(category);
  const form = useForm({
    initial: { name: start?.name ?? '', priority: start?.priority ?? 'None' },
    required: ['name'],
    submit: async (values) => {
      const body = { name: values.name.trim(), priority: values.priority as WorkPriority };
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/request-categories/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...body } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/request-categories', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name }) : t('requestCategories.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <Selector
            {...form.field('priority')}
            label={t('requestCategories.priority')}
            options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
