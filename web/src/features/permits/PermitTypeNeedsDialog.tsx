import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useAllRequestCategories } from '../workCatalog/workCatalog';
import { useTypeOptions } from '../workforce/useTypeOptions';
import { usePermitTypeSteps, type PermitTypeDetails } from './permitTypes';

const listOf = (text: string) => text.split(' ').filter(Boolean);

/** Chooses the kinds of work and the categories whose work needs a permit of the type, from the next start on. */
export function PermitTypeNeedsDialog({ type, onSaved, onClose }: { type: PermitTypeDetails; onSaved: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const [{ item, requirements }] = useState(type);
  const { require, refresh } = usePermitTypeSteps();
  const kinds = useTypeOptions(requirements.flatMap(({ workType }) => (workType ? [workType.id] : [])));
  const categories = useAllRequestCategories();
  const form = useForm({
    initial: {
      workTypeIds: requirements.flatMap(({ workType }) => (workType ? [workType.id] : [])).join(' '),
      categoryIds: requirements.flatMap(({ category }) => (category ? [category.id] : [])).join(' '),
    },
    submit: async ({ workTypeIds, categoryIds }) => {
      await require(item.id, { version: item.version, workTypeIds: listOf(workTypeIds), categoryIds: listOf(categoryIds) });
      onSaved();
    },
  });
  const chosenKinds = form.field('workTypeIds');
  const chosenCategories = form.field('categoryIds');
  const offered = (categories.data ?? []).filter(({ id, isActive }) => isActive || listOf(chosenCategories.value).includes(id));
  return (
    <EditDialog
      title={t('permitTypes.changeNeeds')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={kinds.error ?? categories.error} />
      {!categories.data && !categories.error && <Spinner label={t('common.loading')} />}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <CheckboxList
            label={t('workTypes.title')}
            value={listOf(chosenKinds.value)}
            onChange={(ids) => chosenKinds.onChange(ids.join(' '))}
            {...(chosenKinds.status && { status: chosenKinds.status })}
          >
            {kinds.options.map(({ value, label }) => <CheckboxListItem key={value} value={value} label={label} />)}
          </CheckboxList>
          {offered.length > 0 && (
            <CheckboxList
              label={t('requestCategories.title')}
              value={listOf(chosenCategories.value)}
              onChange={(ids) => chosenCategories.onChange(ids.join(' '))}
              {...(chosenCategories.status && { status: chosenCategories.status })}
            >
              {offered.map(({ id, name }) => <CheckboxListItem key={id} value={id} label={name} />)}
            </CheckboxList>
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
