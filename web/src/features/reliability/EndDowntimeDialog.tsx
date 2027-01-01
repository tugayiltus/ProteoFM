import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { clockTime, latestClearTime } from '../../shell/zonedTime';
import { useOrgId } from '../assets/assets';
import { FailureModeField } from './FailureModeField';
import { SiteTimeInput } from './SiteTimeInput';
import { useSendReliability, type DowntimeItem } from './reliability';
import { useSiteTimes } from './siteTimes';

interface Props { assetName: string; timeZone: string; downtime: DowntimeItem; onClose: () => void }

/** Says when an asset ran again, and what is known by then about the cause. What stays empty stays as it was recorded. */
export function EndDowntimeDialog({ assetName, timeZone, downtime, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const zone = t('workOrders.dueHelp', { zone: timeZone });
  const { send, refresh } = useSendReliability();
  // What the person saw stays the base, also when the list behind it is read again.
  const [{ id, assetId, version, values: before }] = useState(downtime);
  const [now] = useState(() => clockTime(latestClearTime(Date.now(), timeZone), timeZone));
  const times = useSiteTimes<'endedAt'>(timeZone);
  const form = useForm({
    initial: { endedAt: now, failureModeId: before.failureMode?.id ?? '', effect: before.effect ?? '', rootCause: before.rootCause ?? '' },
    required: ['endedAt'],
    submit: async (values) => {
      const body = {
        version,
        endedAt: times.read({ endedAt: values.endedAt }).endedAt ?? '',
        failureModeId: values.failureModeId || null,
        effect: values.effect.trim() || null,
        rootCause: values.rootCause.trim() || null,
      };
      await send([orgId, id, 'end', body], (headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{assetId}/downtimes/{id}/end', {
        params: { path: { orgId, assetId, id } }, body, headers,
      })));
      onClose();
    },
  });
  return (
    <EditDialog
      title={t('reliability.end')}
      subtitle={assetName}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      saveLabel={t('reliability.end')}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <SiteTimeInput
            label={t('reliability.ranAgain')}
            description={zone}
            input={form.field('endedAt')}
            onEntry={(isWrong) => times.onEntry('endedAt', isWrong)}
          />
          {!before.isPlanned && <FailureModeField input={form.field('failureModeId')} present={before.failureMode} />}
          <TextArea {...form.field('effect')} label={t('reliability.effect')} description={t('reliability.keepHelp')} />
          <TextArea {...form.field('rootCause')} label={t('reliability.rootCause')} description={t('reliability.keepHelp')} />
        </VStack>
      </form>
    </EditDialog>
  );
}
