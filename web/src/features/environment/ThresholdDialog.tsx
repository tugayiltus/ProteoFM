import { NumberInput } from '@astryxdesign/core/NumberInput';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { numberInput, useWrongEntries } from '../maintenance/schedule';
import { refuseWrong, useObligationSteps, type ObligationItem } from './environment';

interface Props { item: ObligationItem; onSaved: () => void; onClose: () => void }

const numberOf = (text: string) => (text === '' ? null : Number(text));

/** Writes the next limit. It counts only after another person has approved it. */
export function ThresholdDialog({ item: shown, onSaved, onClose }: Props) {
  const { t } = useTranslation();
  const formId = useId();
  const [item] = useState(shown);
  const { addThreshold, refresh } = useObligationSteps(item.id);
  const wrong = useWrongEntries();
  const form = useForm({
    initial: { least: '', most: '', basis: '' },
    required: ['basis'],
    submit: async ({ least, most, basis }) => {
      refuseWrong(wrong);
      await addThreshold({ least: numberOf(least), most: numberOf(most), basis: basis.trim() });
      onSaved();
    },
  });
  const input = (name: 'least' | 'most') => numberInput({ field: form.field, set: form.set, watch: wrong.watch, name });
  return (
    <EditDialog
      title={t('environment.newLimit')}
      subtitle={item.name}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <Text>{t('environment.newLimitHelp')}</Text>
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <NumberInput {...input('least')} label={t('environment.least')} units={item.unit} isIntegerOnly={false} />
          <NumberInput {...input('most')} label={t('environment.most')} units={item.unit} isIntegerOnly={false} />
          <TextArea {...form.field('basis')} label={t('environment.basis')} description={t('environment.basisHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
