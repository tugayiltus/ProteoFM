import { VStack } from '@astryxdesign/core/Stack';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { SiteTimeInput } from '../reliability/SiteTimeInput';
import { useSiteTimes } from '../reliability/siteTimes';
import { usePermitSteps, type PermitDetails } from './permits';

/** Asks for a new permit after this one. It is a draft that somebody has to decide again. */
export function RenewPermitDialog({ permit, onSaved, onClose }: { permit: PermitDetails; onSaved: (id: string | null) => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const [{ item }] = useState(permit);
  const { renew, refresh } = usePermitSteps(item.id);
  const times = useSiteTimes<'validFrom' | 'validUntil'>(item.timeZone);
  const form = useForm({
    initial: { validFrom: '', validUntil: '' },
    required: ['validFrom', 'validUntil'],
    submit: async (values) => {
      const { validFrom, validUntil } = times.read(values);
      const saved = await renew({ validFrom: validFrom ?? '', validUntil: validUntil ?? '' });
      onSaved(saved?.item.id ?? null);
    },
  });
  const description = t('workOrders.dueHelp', { zone: item.timeZone });
  return (
    <EditDialog
      title={t('permits.actions.Renew')}
      subtitle={item.workOrderTitle}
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
          {(['validFrom', 'validUntil'] as const).map((name) => (
            <SiteTimeInput
              key={name}
              label={t(`permits.${name}`)}
              description={description}
              input={form.field(name)}
              onEntry={(isWrong) => times.onEntry(name, isWrong)}
            />
          ))}
        </VStack>
      </form>
    </EditDialog>
  );
}
