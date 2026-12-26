import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import type { Locale } from '../../i18n';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { FormLanguage } from './FormLanguage';
import { useReadyForm, type ReadyForm } from './gallery';
import { editProcedureAddress, PROCEDURES_ADDRESS } from './procedures';
import { limited, LONGEST } from './textLimits';
import { useCopyReadyForm } from './useProcedureChanges';

interface Props { form: ReadyForm; language: Locale; onReload: (outdated: number) => void; onClose: () => void }

/** Copies a ready form into the library as a draft. The server refuses it when the form is newer than the one that was shown. */
export function CopyReadyFormDialog({ form: shown, language: first, onReload, onClose }: Props) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const formId = useId();
  // The version that the person has looked at, also when the page behind the dialog reads the form again.
  const [start] = useState(shown);
  const [language, setLanguage] = useState(first);
  const { data, error } = useReadyForm(start.code, language);
  // The texts of the last language stay until the new ones are there, and the sentence would name the wrong title.
  const title = data?.language === language ? data.form.title : null;
  const copy = useCopyReadyForm(start.code);
  const form = useForm({
    initial: { code: start.code, title: '' },
    required: ['code'],
    submit: async ({ code, title }) => {
      const id = await copy({ code: code.trim(), version: start.version, title: title.trim() || null, language });
      onClose();
      await navigate(id ? editProcedureAddress(id) : PROCEDURES_ADDRESS);
    },
  });
  return (
    <EditDialog
      title={t('procedures.copyTitle', { name: start.title })}
      subtitle={t('procedures.fromVersion', { number: start.version })}
      error={form.error}
      isUnsaved={form.isUnsaved || (language !== first && !form.isPending)}
      isSaving={form.isPending}
      saveLabel={t('procedures.copy')}
      form={formId}
      onReload={() => onReload(start.version)}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text>{t('procedures.copyReadyHelp')}</Text>
          <FormLanguage value={language} onChange={setLanguage} />
          <TextInput
            {...limited(form.field('title'), LONGEST.title)}
            label={t('procedures.name')}
            {...(title !== null && { description: t('procedures.copyReadyTitleHelp', { name: title }) })}
          />
          <TextInput
            {...limited(form.field('code'), LONGEST.code)}
            label={t('locations.code')}
            description={t('procedures.copyReadyCodeHelp')}
            hasAutoCorrect={false}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
