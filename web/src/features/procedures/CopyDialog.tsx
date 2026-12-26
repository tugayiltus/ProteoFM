import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { procedureAddress, type ProcedureItem } from './procedures';
import { limited, LONGEST } from './textLimits';
import { useProcedureChanges } from './useProcedureChanges';

/** Makes a new procedure from the draft or from a published version. Later changes of the original do not reach the copy. */
export function CopyDialog({ procedure, number, onClose }: { procedure: ProcedureItem; number: number | null; onClose: () => void }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const formId = useId();
  const [start] = useState(procedure);
  const { copy, refresh } = useProcedureChanges(start.id);
  const form = useForm({
    initial: { code: '', title: t('procedures.copyName', { name: start.title }) },
    required: ['code', 'title'],
    submit: async ({ code, title }) => {
      const id = await copy({ code: code.trim(), title: title.trim(), number });
      onClose();
      if (id) {
        await navigate(procedureAddress(id));
      }
    },
  });
  return (
    <EditDialog
      title={t('procedures.copyTitle', { name: start.title })}
      subtitle={number === null ? t('procedures.fromDraft') : t('procedures.fromVersion', { number })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('procedures.copy')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('procedures.copyHelp')}</Text>
          <TextInput {...limited(form.field('code'), LONGEST.code)} label={t('locations.code')} hasAutoCorrect={false} />
          <TextInput {...limited(form.field('title'), LONGEST.title)} label={t('procedures.name')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
