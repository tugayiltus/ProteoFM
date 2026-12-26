import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { useRefreshTemplates, type WorkOrderTemplateItem } from './templates';

const BAD_REQUEST = 400;

/** The server replaces the whole template, so what this form does not show goes back as it came. */
const unshownValues = ({ department, procedure, followUps }: WorkOrderTemplateItem) => ({
  departmentId: department?.id ?? null,
  procedureId: procedure?.id ?? null,
  followUps: followUps.map(({ fieldId, templateId }) => ({ fieldId, templateId })),
});

/** What a new or an existing template puts into the form of new work. */
export function TemplateDialog({ template, onClose }: { template: WorkOrderTemplateItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshTemplates();
  const formId = useId();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(template);
  const [type, setType] = useState<Entry | null>(start && { id: start.workType.id, label: typeName(t, start.workType) });
  // The field keeps a text that is no number to itself, so the form would send the number before it.
  const isEstimateWrong = useRef(false);
  const form = useForm({
    initial: {
      name: start?.name ?? '',
      title: start?.title ?? '',
      description: start?.description ?? '',
      workTypeId: start?.workType.id ?? '',
      priority: start?.priority ?? 'None',
      estimateMinutes: start?.estimateMinutes?.toString() ?? '',
    },
    required: ['name', 'title', 'description', 'workTypeId'],
    submit: async (values) => {
      if (isEstimateWrong.current) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { estimateMinutes: ['invalid'] });
      }

      const body = {
        name: values.name.trim(),
        title: values.title.trim(),
        description: values.description.trim(),
        workTypeId: values.workTypeId,
        priority: oneOf(PRIORITIES, values.priority) ?? 'None',
        estimateMinutes: values.estimateMinutes === '' ? null : Number(values.estimateMinutes),
      };
      await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/work-order-templates/{id}', {
          params: { path: { orgId, id: start.id } },
          body: { version: start.version, ...body, ...unshownValues(start) },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/work-order-templates', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
    },
  });
  const { value: estimate, ...estimateField } = form.field('estimateMinutes');
  return (
    <EditDialog
      title={start ? t('departments.editTitle', { name: start.name }) : t('templates.add')}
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
          <TextInput {...form.field('title')} label={t('requests.subject')} />
          <TextArea {...form.field('description')} label={t('requests.description')} />
          <WorkTypePicker
            value={type}
            onChange={(next) => {
              setType(next);
              form.set('workTypeId', next?.id ?? '');
            }}
            status={form.field('workTypeId').status}
          />
          <Selector
            {...form.field('priority')}
            label={t('requestCategories.priority')}
            options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
          />
          <NumberInput
            {...estimateField}
            label={t('workOrders.estimate')}
            units={t('workOrders.minutes')}
            value={estimate === '' ? null : Number(estimate)}
            onChange={(value) => form.set('estimateMinutes', value?.toString() ?? '')}
            onEntryErrorChange={(error) => {
              isEstimateWrong.current = error !== null;
            }}
            isIntegerOnly
            hasClear
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
