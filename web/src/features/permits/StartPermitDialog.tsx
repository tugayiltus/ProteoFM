import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { usePermitSteps, type PermitDetails } from './permits';

/** Somebody at the place confirms every precondition. Only then the work may begin. */
export function StartPermitDialog({ permit, onSaved, onClose }: { permit: PermitDetails; onSaved: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const [{ item, version, terms }] = useState(permit);
  const { start, refresh } = usePermitSteps(item.id);
  const form = useForm({
    initial: { confirmed: '' },
    required: ['confirmed'],
    submit: async ({ confirmed }) => {
      await start({ version, confirmed: confirmed.split(' ').map(Number).sort((one, other) => one - other) });
      onSaved();
    },
  });
  const confirmed = form.field('confirmed');
  return (
    <EditDialog
      title={t('permits.actions.Start')}
      subtitle={item.workOrderTitle}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('permits.actions.Start')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <CheckboxList
          label={t('permits.preconditions')}
          description={t('permits.confirmHelp')}
          value={confirmed.value.split(' ').filter(Boolean)}
          onChange={(numbers) => confirmed.onChange(numbers.join(' '))}
          isRequired
          {...(confirmed.status && { status: confirmed.status })}
        >
          {terms.preconditions.map((line, number) => <CheckboxListItem key={line} value={String(number)} label={line} />)}
        </CheckboxList>
      </form>
    </EditDialog>
  );
}
