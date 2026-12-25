import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { useRefreshCategories, type CategoryItem } from './categories';

/** The name and the code of a new or an existing category. */
export function CategoryDialog({ category, onClose }: { category: CategoryItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshCategories();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(category);
  const form = useForm({
    initial: { name: start?.name ?? '', code: start?.code ?? '' },
    required: ['name', 'code'],
    submit: async (values) => {
      const body = { name: values.name.trim(), code: values.code.trim() };
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/asset-categories/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...body } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/asset-categories', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={start ? t('categories.editTitle', { name: start.name }) : t('categories.add')}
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
          <TextInput {...form.field('code')} label={t('locations.code')} hasAutoCorrect={false} />
        </VStack>
      </form>
    </EditDialog>
  );
}
