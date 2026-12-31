import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { DateAndTimeInput } from '../../shell/DateAndTimeInput';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { onlyInstantOf } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { useSendWork } from './fulfilment';
import { useRefreshWorkOrders, type WorkOrderDetails } from './workOrders';

const BAD_REQUEST = 400;

/** Puts work that nobody has started aside until a time on the clocks of its site. */
export function PostponeDialog({ workOrder, onDone, onClose }: { workOrder: WorkOrderDetails; onDone: () => void; onClose: () => void }) {
  const { t } = useTranslation();
  const formId = useId();
  const orgId = useOrgId();
  const refresh = useRefreshWorkOrders();
  const send = useSendWork();
  // A second try has to be the same request, also when the page behind has been read again.
  const [{ id, title, timeZone, version }] = useState(workOrder);
  const isWrongTime = useRef(false);
  const form = useForm({
    initial: { until: '' },
    required: ['until'],
    submit: async (values) => {
      const until = onlyInstantOf(values.until, timeZone);
      if (isWrongTime.current || until === null) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { until: [isWrongTime.current ? 'invalid' : 'clock_change'] });
      }

      const body = { version, until };
      await send([orgId, id, 'postpone', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/postpone', { params: { path: { orgId, id } }, body, headers }))
      ));
      onDone();
      onClose();
    },
  });
  const { value, status } = form.field('until');
  return (
    <EditDialog
      title={t('workOrders.postpone')}
      subtitle={title}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('workOrders.postpone')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <DateAndTimeInput
          label={t('fieldWork.postponedUntil')}
          description={t('workOrders.dueHelp', { zone: timeZone })}
          value={value}
          onChange={(next) => form.set('until', next)}
          onEntryErrorChange={(error) => {
            isWrongTime.current = error !== null;
          }}
          isRequired
          hasClear
          {...(status && { status })}
        />
      </form>
    </EditDialog>
  );
}
