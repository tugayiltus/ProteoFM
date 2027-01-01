import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { PRIORITIES, useRefreshRequestCategories, type RequestCategoryItem, type WorkPriority } from './workCatalog';

const SHORTEST_TIME = 1;
const BAD_REQUEST = 400;
const YES = 'yes';
const asText = (value: boolean | undefined) => (value ? YES : '');

/** The name, the priority and the needed evidence of a new or an existing request category. */
export function RequestCategoryDialog({ category, onClose }: { category: RequestCategoryItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const refresh = useRefreshRequestCategories();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(category);
  // The field keeps a text that is no number to itself, so the form would send the number before it.
  const isTimeWrong = useRef(false);
  const form = useForm({
    initial: {
      name: start?.name ?? '',
      priority: start?.priority ?? 'None',
      requiresPhoto: asText(start?.requiresPhoto),
      requiresClosureCode: asText(start?.requiresClosureCode),
      leastMinutes: start?.leastMinutes?.toString() ?? '',
    },
    required: ['name'],
    submit: async (values) => {
      if (isTimeWrong.current) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { leastMinutes: ['invalid'] });
      }

      const body = {
        name: values.name.trim(),
        priority: values.priority as WorkPriority,
        requiresPhoto: values.requiresPhoto === YES,
        requiresClosureCode: values.requiresClosureCode === YES,
        leastMinutes: values.leastMinutes === '' ? null : Number(values.leastMinutes),
      };
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/request-categories/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...body } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/request-categories', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
    },
  });
  const { value: least, ...leastField } = form.field('leastMinutes');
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
          <Text weight="semibold">{t('requestCategories.evidence')}</Text>
          <CheckboxInput
            label={t('requestCategories.requiresPhoto')}
            value={form.values.requiresPhoto === YES}
            onChange={(value) => form.set('requiresPhoto', asText(value))}
          />
          <CheckboxInput
            label={t('requestCategories.requiresClosureCode')}
            value={form.values.requiresClosureCode === YES}
            onChange={(value) => form.set('requiresClosureCode', asText(value))}
          />
          <NumberInput
            {...leastField}
            label={t('requestCategories.leastMinutes')}
            units={t('workOrders.minutes')}
            value={least === '' ? null : Number(least)}
            onChange={(value) => form.set('leastMinutes', value?.toString() ?? '')}
            onEntryErrorChange={(error) => {
              isTimeWrong.current = error !== null;
            }}
            min={SHORTEST_TIME}
            isIntegerOnly
            hasClear
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
