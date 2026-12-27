import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { VStack } from '@astryxdesign/core/Stack';
import { useId, useRef, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import type { Form } from '../../shell/useForm';
import { isClockTime, onlyInstantOf } from '../../shell/zonedTime';
import { refused } from '../parts/useNumbers';

type Field = ReturnType<Form<string>['field']>;

/** A dialog that sends one change. */
export function VendorDialog({ title, subtitle, saveLabel, form, refresh, onClose, children }: {
  title: string; subtitle?: string | undefined; saveLabel?: string;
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

/** Reads a moment by the clocks of one time zone. A text that is no time stays with its input, so it must stop the form. */
export function useMoment(timeZone: string) {
  const isWrong = useRef(false);
  return {
    timeZone,
    watch: (error: object | null) => {
      isWrong.current = error !== null;
    },
    instantOf: (name: string, clock: string) => {
      const instant = onlyInstantOf(clock, timeZone);
      if (isWrong.current || instant === null) {
        throw refused({ [name]: [isWrong.current ? 'invalid' : 'clock_change'] });
      }

      return instant;
    },
  };
}

export function MomentField({ label, help, field, moment }: { label: string; help?: string; field: Field; moment: ReturnType<typeof useMoment> }) {
  const { t } = useTranslation();
  const { value, status } = field;
  return (
    <DateTimeInput
      label={label}
      description={[help, t('vendors.zone', { zone: moment.timeZone })].filter(Boolean).join(' ')}
      value={isClockTime(value) ? value : undefined}
      onChange={(next) => field.onChange(next ?? '')}
      onEntryErrorChange={moment.watch}
      isRequired={field.isRequired}
      hasClear
      {...(status && { status })}
    />
  );
}
