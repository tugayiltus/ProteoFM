import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { DayInput } from '../assets/DayInput';
import { useWrongEntries } from '../maintenance/schedule';
import { refuseWrong, useObligationSteps, type DocumentItem, type ObligationItem } from './environment';

interface Props {
  item: ObligationItem;
  /** The document that the new one takes the place of. */
  renewed: DocumentItem | null;
  onSaved: () => void;
  onClose: () => void;
}

/** Adds a document, or the one that follows an earlier one. The earlier one stays. */
export function DocumentDialog({ item, renewed: shown, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const [renewed] = useState(shown);
  const { addDocument, refresh } = useObligationSteps(item.id);
  const wrong = useWrongEntries();
  const form = useForm({
    initial: { name: renewed?.name ?? '', documentNumber: '', validUntil: '' },
    required: ['name'],
    submit: async ({ name, documentNumber, validUntil }) => {
      refuseWrong(wrong);
      await addDocument({ name: name.trim(), documentNumber: documentNumber.trim() || null, validUntil: validUntil || null, renewsId: renewed?.id ?? null });
      onSaved();
    },
  });
  return (
    <EditDialog
      title={renewed ? t('environment.renewDocument', { name: renewed.name }) : t('environment.newDocument')}
      subtitle={item.name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('environment.documentHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('environment.documentName')} />
          <TextInput {...form.field('documentNumber')} label={t('checks.documentNumber')} />
          <DayInput label={t('checks.validUntil')} input={form.field('validUntil')} onEntryErrorChange={wrong.watch('validUntil')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
