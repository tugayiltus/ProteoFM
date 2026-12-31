import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { oneOf, type Entry } from '../assets/assets';
import { RequestCategoryPicker, WorkTypePicker } from '../workCatalog/CatalogPickers';
import { PRIORITIES, typeName } from '../workCatalog/workCatalog';
import { useCodeChanges, type MachineCodeItem } from './machines';

/** What a code means, and whether it opens a downtime with one work order. System and code never change, because alarms belong to them. */
export function CodeDialog({ edited, onClose }: { edited?: MachineCodeItem; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const { add, change, refresh } = useCodeChanges();
  const [type, setType] = useState<Entry | null>(edited?.workType ? { id: edited.workType.id, label: typeName(t, edited.workType) } : null);
  const [category, setCategory] = useState<Entry | null>(edited?.category ? { id: edited.category.id, label: edited.category.name } : null);
  const [isDowntime, setIsDowntime] = useState(edited?.isDowntime ?? false);
  const form = useForm({
    initial: {
      sourceSystem: edited?.sourceSystem ?? '',
      code: edited?.code ?? '',
      meaning: edited?.meaning ?? '',
      workTypeId: edited?.workType?.id ?? '',
      categoryId: edited?.category?.id ?? '',
      priority: edited?.priority ?? 'Medium',
    },
    required: () => ['sourceSystem', 'code', 'meaning', ...(isDowntime ? ['workTypeId' as const, 'priority' as const] : [])],
    submit: async (values) => {
      const terms = {
        meaning: values.meaning.trim(),
        isDowntime,
        // Only a downtime makes work, so only then there is something to say about it.
        workTypeId: isDowntime ? values.workTypeId : null,
        categoryId: isDowntime ? values.categoryId || null : null,
        priority: isDowntime ? oneOf(PRIORITIES, values.priority) : null,
      };
      await (edited
        ? change(edited.id, { version: edited.version, terms })
        : add({ sourceSystem: values.sourceSystem.trim(), code: values.code.trim(), terms }));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t(edited ? 'machines.changeCode' : 'machines.newCode')}
      {...(edited && { subtitle: `${edited.code}, ${edited.sourceSystem}` })}
      error={form.error}
      isUnsaved={form.isUnsaved || isDowntime !== (edited?.isDowntime ?? false)}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!edited && (
            <>
              <TextInput {...form.field('sourceSystem')} label={t('machines.system')} description={t('machines.systemHelp')} />
              <TextInput {...form.field('code')} label={t('machines.code')} description={t('machines.codeHelp')} />
            </>
          )}
          <TextInput {...form.field('meaning')} label={t('machines.meaning')} description={t('machines.meaningHelp')} />
          <CheckboxInput
            label={t('machines.isDowntime')}
            description={t('machines.isDowntimeHelp')}
            value={isDowntime}
            onChange={setIsDowntime}
          />
          {isDowntime && (
            <>
              <WorkTypePicker
                value={type}
                onChange={(next) => {
                  setType(next);
                  form.set('workTypeId', next?.id ?? '');
                }}
                status={form.field('workTypeId').status}
              />
              <RequestCategoryPicker
                value={category}
                onChange={(next) => {
                  setCategory(next);
                  form.set('categoryId', next?.id ?? '');
                }}
                status={form.field('categoryId').status}
                isRequired={false}
              />
              <Selector
                {...form.field('priority')}
                label={t('requestCategories.priority')}
                options={PRIORITIES.map((value) => ({ value, label: t(`priority.${value}`) }))}
              />
            </>
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
