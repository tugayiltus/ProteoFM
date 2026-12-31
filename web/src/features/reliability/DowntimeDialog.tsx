import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextArea } from '@astryxdesign/core/TextArea';
import { useId, useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { clockTime, latestClearTime } from '../../shell/zonedTime';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { useOrgId, type Entry } from '../assets/assets';
import { FailureModeField } from './FailureModeField';
import { SiteTimeInput } from './SiteTimeInput';
import { useSendReliability, type DowntimeItem } from './reliability';
import { useSiteTimes, type KnownTime } from './siteTimes';

const PLANNED = 'planned';
const UNPLANNED = 'unplanned';
const ALWAYS = ['isPlanned', 'startedAt', 'reason'] as const;

interface Props {
  asset: { id: string; name: string };
  timeZone: string;
  /** The downtime to correct. Without one a new downtime is recorded. */
  downtime: DowntimeItem | null;
  onClose: () => void;
}

/** Work on the same asset. */
function WorkPicker({ assetId, value, onChange }: { assetId: string; value: Entry | null; onChange: (entry: Entry | null) => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), assetId, pageSize: LARGEST_ANSWER };
    const { items } = await unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders', { params: { path: { orgId }, query } }));
    return items.map(({ id, number, title }) => ({ id, label: `${number} ${title}` }));
  }, [orgId, assetId]);
  return (
    <RecordPicker
      label={t('reliability.work')}
      placeholder={t('reliability.findWork')}
      none={t('reliability.noWork')}
      find={find}
      value={value}
      onChange={onChange}
      status={undefined}
    />
  );
}

/** Records when an asset stood still, or corrects what was recorded. A correction needs a reason, and the values before stay. */
export function DowntimeDialog({ asset, timeZone, downtime, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const zone = t('workOrders.dueHelp', { zone: timeZone });
  const { send, refresh } = useSendReliability();
  // What the person saw stays the base, also when the list behind it is read again.
  const [start] = useState(downtime);
  const [now] = useState(() => clockTime(latestClearTime(Date.now(), timeZone), timeZone));
  const known = (instant: string | null | undefined): KnownTime | undefined => (
    instant ? { clock: clockTime(instant, timeZone), instant } : undefined
  );
  const before = start?.values;
  const startedBefore = known(before?.startedAt);
  const endedBefore = known(before?.endedAt);
  const times = useSiteTimes<'startedAt' | 'endedAt'>(timeZone, {
    ...(startedBefore && { startedAt: startedBefore }),
    ...(endedBefore && { endedAt: endedBefore }),
  });
  const [work, setWork] = useState<Entry | null>(before?.work ? { id: before.work.id, label: `${before.work.number} ${before.work.title}` } : null);
  const form = useForm({
    initial: {
      isPlanned: before ? (before.isPlanned ? PLANNED : UNPLANNED) : '',
      startedAt: startedBefore?.clock ?? now,
      endedAt: endedBefore?.clock ?? '',
      failureModeId: before?.failureMode?.id ?? '',
      reason: before?.reason ?? '',
      effect: before?.effect ?? '',
      rootCause: before?.rootCause ?? '',
      correctionReason: '',
    },
    required: start ? [...ALWAYS, 'correctionReason'] : ALWAYS,
    submit: async (values) => {
      const isPlanned = values.isPlanned === PLANNED;
      const { startedAt, endedAt } = times.read({ startedAt: values.startedAt, endedAt: values.endedAt });
      const body = {
        isPlanned,
        startedAt: startedAt ?? '',
        endedAt,
        failureModeId: isPlanned ? null : values.failureModeId || null,
        reason: values.reason.trim(),
        effect: values.effect.trim() || null,
        rootCause: values.rootCause.trim() || null,
        workOrderId: work?.id ?? null,
      };
      if (start) {
        const correction = { ...body, version: start.version, correctionReason: values.correctionReason.trim() };
        await send([orgId, start.id, 'correct', correction], (headers) => unwrap(api.PUT('/api/v1/orgs/{orgId}/assets/{assetId}/downtimes/{id}', {
          params: { path: { orgId, assetId: asset.id, id: start.id } }, body: correction, headers,
        })));
      } else {
        await send([orgId, asset.id, 'downtime', body], (headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{assetId}/downtimes', {
          params: { path: { orgId, assetId: asset.id } }, body, headers,
        })));
      }

      onClose();
    },
  });
  return (
    <EditDialog
      title={t(start ? 'reliability.correctTitle' : 'reliability.record')}
      subtitle={asset.name}
      error={form.error}
      isUnsaved={form.isUnsaved || work?.id !== before?.work?.id}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...form.field('isPlanned')}
            label={t('reliability.kind')}
            description={t('reliability.kindHelp')}
            placeholder={t('common.choose')}
            options={[{ value: UNPLANNED, label: t('reliability.UnplannedStop') }, { value: PLANNED, label: t('reliability.PlannedStop') }]}
          />
          <SiteTimeInput
            label={t('fieldWork.startedAt')}
            description={zone}
            input={form.field('startedAt')}
            onEntry={(isWrong) => times.onEntry('startedAt', isWrong)}
          />
          <SiteTimeInput
            label={t('fieldWork.endedAt')}
            description={`${t('reliability.openHelp')} ${zone}`}
            input={form.field('endedAt')}
            onEntry={(isWrong) => times.onEntry('endedAt', isWrong)}
          />
          {form.values.isPlanned === UNPLANNED && <FailureModeField input={form.field('failureModeId')} present={before?.failureMode ?? null} />}
          <TextArea {...form.field('reason')} label={t('reliability.reason')} />
          <TextArea {...form.field('effect')} label={t('reliability.effect')} />
          <TextArea {...form.field('rootCause')} label={t('reliability.rootCause')} />
          <WorkPicker assetId={asset.id} value={work} onChange={setWork} />
          {start && <TextArea {...form.field('correctionReason')} label={t('reliability.correctionReason')} description={t('reliability.correctionHelp')} />}
        </VStack>
      </form>
    </EditDialog>
  );
}
