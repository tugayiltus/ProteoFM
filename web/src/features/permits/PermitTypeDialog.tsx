import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { usePermitTypeSteps, type PermitTypeItem } from './permitTypes';

interface Props {
  /** The type that is being changed. */
  edited?: PermitTypeItem;
  onSaved: (id: string | null) => void;
  onClose: () => void;
}

/** Names a type and says whether it is in use. A given type keeps its name. */
export function PermitTypeDialog({ edited, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const [type] = useState(edited);
  const { create, update, refresh } = usePermitTypeSteps();
  const isGiven = Boolean(type?.key);
  const form = useForm({
    initial: { name: type?.name ?? '', isActive: String(type?.isActive ?? true) },
    required: isGiven ? [] : ['name'],
    submit: async ({ name, isActive }) => {
      const saved = type
        ? await update(type.id, { version: type.version, name: isGiven ? null : name.trim(), isActive: isActive === 'true' })
        : await create({ name: name.trim() });
      onSaved(saved?.item.id ?? null);
    },
  });
  return (
    <EditDialog
      title={t(type ? 'permitTypes.edit' : 'permitTypes.add')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {!isGiven && <TextInput {...form.field('name')} label={t('permitTypes.name')} />}
          {type && (
            <CheckboxInput
              label={t('permitTypes.isActive')}
              description={t('permitTypes.isActiveHelp')}
              value={form.values.isActive === 'true'}
              onChange={(value) => form.set('isActive', String(value))}
            />
          )}
        </VStack>
      </form>
    </EditDialog>
  );
}
