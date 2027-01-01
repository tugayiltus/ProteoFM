import { VStack } from '@astryxdesign/core/Stack';
import { useId, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { Form } from '../../shell/useForm';
import type { useMoment } from './useMoment';

type Field = ReturnType<Form<string>['field']>;

/** A dialog that sends one change. */
export function VendorDialog({ title, subtitle, saveLabel, isDestructive = false, form, refresh, onClose, children }: {
  title: string; subtitle?: string | undefined; saveLabel?: string; isDestructive?: boolean;
  form: Pick<Form<string>, 'error' | 'isUnsaved' | 'isPending' | 'formProps'>;
  /** Reads again what the page behind the dialog shows. */
  refresh: () => Promise<void>;
  onClose: () => void; children: ReactNode;
}) {
  const formId = useId();
  return (
    <EditDialog
      title={title}
      {...(subtitle && { subtitle })}
      {...(saveLabel && { saveLabel })}
      isDestructive={isDestructive}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      // What the dialog showed is old. The person opens it again with what the server says now.
      onReload={() => {
        void refresh();
        onClose();
      }}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}><VStack gap={4}>{children}</VStack></form>
    </EditDialog>
  );
}

export function MomentField({ label, help, field, moment }: { label: string; help?: string; field: Field; moment: ReturnType<typeof useMoment> }) {
  const { t } = useTranslation();
  const { value, status } = field;
  return (
    <DateAndTimeInput
      label={label}
      description={[help, t('vendors.zone', { zone: moment.timeZone })].filter(Boolean).join(' ')}
      value={value}
      onChange={field.onChange}
      onEntryErrorChange={moment.watch}
      isRequired={field.isRequired}
      hasClear
      {...(status && { status })}
    />
  );
}
