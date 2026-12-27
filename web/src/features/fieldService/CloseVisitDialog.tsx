import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useRefreshWorkforce } from '../workforce/workforce';
import type { VisitItem } from './fieldService';
import { useVisitChanges } from './useVisitChanges';

/** Ends a visit that somebody has begun and cannot finish. It makes up neither an end nor a length. */
export function CloseVisitDialog({ visit, onDone, onClose }: { visit: VisitItem; onDone: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const refresh = useRefreshWorkforce();
  const { close } = useVisitChanges();
  // A second try has to be the same request, also when the page behind has been read again.
  const [{ id, version, personName }] = useState(visit);
  const form = useForm({
    initial: { reason: '' },
    required: ['reason'],
    submit: async ({ reason }) => {
      await close(id, { version, reason: reason.trim() });
      onDone();
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('fieldService.closeVisit')}
      {...(personName && { subtitle: personName })}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('fieldService.closeVisit')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Text color="secondary">{t('fieldService.closeVisitHelp')}</Text>
          <TextArea {...form.field('reason')} label={t('approvals.reason')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
