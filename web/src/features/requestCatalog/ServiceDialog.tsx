import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { fullName } from '../departments/departments';
import { useNumberEntries } from '../fieldRules/useNumberEntries';
import { useLocationTree } from '../locations/locations';
import { CategorySelector } from './CategorySelector';
import { useAllDepartments, useRefreshServices, type ServiceItem } from './catalog';
import { ICONS, type IconName } from './icons';

export const LARGEST_POSITION = 100_000;
const BETWEEN = ',';
/** The form keeps every value as text. Ids never hold a comma. */
const asList = (text: string) => text.split(BETWEEN).filter(Boolean);

interface Props { service: ServiceItem | null; onSaved?: (service: ServiceItem) => void; onClose: () => void }

/** What a service is called, where it stands and who can choose it. Its form is written in the editor. */
export function ServiceDialog({ service, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshServices();
  const formId = useId();
  // What the person saw stays the base, also when the page behind it is read again.
  const [start] = useState(service);
  const { data: tree, error: treeError } = useLocationTree();
  const { data: departments, error: departmentsError } = useAllDepartments();
  const { watch, requireReadable } = useNumberEntries();
  const form = useForm({
    initial: {
      categoryId: start?.categoryId ?? '',
      title: start?.title ?? '',
      description: start?.description ?? '',
      icon: start?.icon ?? '',
      position: String(start?.position ?? 0),
      facilityIds: start?.facilityIds.join(BETWEEN) ?? '',
      departmentIds: start?.departmentIds.join(BETWEEN) ?? '',
    },
    required: ['categoryId', 'title'],
    submit: async (values) => {
      requireReadable();
      const body = {
        categoryId: values.categoryId,
        title: values.title.trim(),
        description: values.description.trim() || null,
        icon: values.icon || null,
        position: Number(values.position),
        facilityIds: asList(values.facilityIds),
        departmentIds: asList(values.departmentIds),
      };
      const saved = await (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/request-definitions/{id}', { params: { path: { orgId, id: start.id } }, body: { version: start.version, ...body } }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/request-definitions', { params: { path: { orgId } }, body })));
      await refresh();
      onClose();
      onSaved?.(saved);
    },
  });
  const many = (name: 'facilityIds' | 'departmentIds') => ({
    value: asList(form.values[name]),
    onChange: (ids: string[]) => form.set(name, ids.join(BETWEEN)),
    triggerDisplay: 'labels' as const,
    hasSearch: true,
  });
  return (
    <EditDialog
      title={start ? t('requestCatalog.settingsTitle', { name: start.title }) : t('requestCatalog.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <ProblemBanner error={treeError ?? departmentsError} />
          <CategorySelector
            label={t('requestCatalog.category')}
            placeholder={t('common.choose')}
            value={form.values.categoryId}
            onChange={(id) => form.set('categoryId', id)}
            status={form.field('categoryId').status}
            isRequired
          />
          <TextInput {...form.field('title')} label={t('requestCatalog.name')} description={t(start ? 'requestCatalog.nameLater' : 'requestCatalog.nameHelp')} />
          <TextArea {...form.field('description')} label={t('requests.description')} />
          <Selector
            label={t('requestCatalog.icon')}
            placeholder={t('requestCatalog.noIcon')}
            value={form.values.icon || null}
            options={(Object.keys(ICONS) as IconName[]).map((value) => ({ value, label: t(`requestCatalog.icons.${value}`) }))}
            onChange={(value) => form.set('icon', value ?? '')}
            hasClear
          />
          <NumberInput
            label={t('requestCatalog.position')}
            description={t('requestCatalog.positionHelp')}
            value={Number(form.values.position)}
            onChange={(value) => form.set('position', String(value))}
            onEntryErrorChange={watch('position')}
            min={0}
            max={LARGEST_POSITION}
            isIntegerOnly
          />
          <MultiSelector
            {...many('facilityIds')}
            label={t('requestCatalog.facilities')}
            description={t('requestCatalog.facilitiesHelp')}
            placeholder={t('requestCatalog.everyFacility')}
            options={(tree ?? []).filter(({ kind }) => kind === 'Facility').map(({ id, name }) => ({ value: id, label: name }))}
          />
          <MultiSelector
            {...many('departmentIds')}
            label={t('requestCatalog.departments')}
            description={t('requestCatalog.departmentsHelp')}
            placeholder={t('requestCatalog.everyDepartment')}
            options={(departments ?? []).map(({ id, path, name }) => ({ value: id, label: fullName(path, name) }))}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
