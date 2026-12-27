import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES } from '../../i18n';
import { EditDialog } from '../../shell/EditDialog';
import { useForm } from '../../shell/useForm';
import type { WorkOrderStatus } from '../workOrders/workOrders';
import { useStatusNameChanges } from './workflows';

interface Props { status: WorkOrderStatus; names: Readonly<Record<string, string>>; onClose: () => void }

/** The own name of one state in each language. An empty one shows the name of the app. */
export function StatusNamesDialog({ status, names, onClose }: Props) {
  const { t } = useTranslation();
  const { set, refresh } = useStatusNameChanges();
  const formId = useId();
  // What the person saw stays the base, also when the account behind it is read again.
  const [start] = useState(names);
  const form = useForm<string>({
    initial: Object.fromEntries(LOCALES.map((locale) => [locale, start[locale] ?? ''])),
    serverNames: Object.fromEntries(LOCALES.map((locale) => [locale, `names.${locale}`])),
    submit: async (values) => {
      await set(status, Object.fromEntries(LOCALES.flatMap((locale) => {
        const name = values[locale]?.trim();
        return name ? [[locale, name]] : [];
      })));
      await refresh();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('workflows.states.editTitle', { name: t(`workStatus.${status}`) })}
      subtitle={t('workflows.states.editHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          {LOCALES.map((locale) => <TextInput key={locale} {...form.field(locale)} label={t(`language.${locale}`)} />)}
        </VStack>
      </form>
    </EditDialog>
  );
}
