import { RadioList, RadioListItem } from '@astryxdesign/core/RadioList';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, ApiError, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { CreationConditions } from '../fieldRules/CreationConditions';
import { useCreationConditions } from '../fieldRules/creation';
import { TargetFields } from '../workOrders/TargetFields';
import { useTarget } from '../workOrders/useTarget';
import { workOrderAddress } from '../workOrders/workOrders';
import { BookingFields } from '../workforce/BookingFields';
import { minutesOf } from '../workforce/booking';
import { startAt } from '../workforce/schedule';
import { useMoments } from '../workforce/useMoments';
import { changeOf, useRefreshSuggestions, type SuggestionItem, type SuggestionPreviewItem } from './suggestions';

const SCHEDULE_CODES = 'schedule.';
const WAYS = ['later', 'target', 'time'] as const;

/** The person or the time was refused, and not the suggestion. */
const isAboutTime = (error: unknown) => error instanceof ApiError && error.code.startsWith(SCHEDULE_CODES);

/** Makes the work. It goes to nobody as long as the planner names nobody, and the proposed person is only filled in to be confirmed. */
export function ApproveDialog({ item, preview, timeZone, onClose }: {
  item: SuggestionItem;
  preview: SuggestionPreviewItem | undefined;
  timeZone: string;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const navigate = useNavigate();
  const refresh = useRefreshSuggestions();
  const formId = useId();
  // The version and the proposal stay the ones that the person saw when the dialog opened.
  const [{ id, version, facilityId, workTypeId, estimate }] = useState(() => {
    const { workTypeId, estimateMinutes } = changeOf(item);
    return { id: item.id, version: item.version, facilityId: item.facilityId, workTypeId, estimate: estimateMinutes };
  });
  const [offered] = useState(() => (preview?.startsAt ? startAt(preview.startsAt, timeZone) : { startsAt: '', instant: null }));
  const creation = useCreationConditions(workTypeId ?? '');
  const { watch, read } = useMoments(['startsAt'], timeZone, { startsAt: offered });
  const form = useForm({
    initial: {
      way: 'later', assigneeId: '', teamId: '', departmentId: '', membershipId: preview?.person?.id ?? '', startsAt: offered.startsAt,
      minutes: estimate?.toString() ?? '',
    },
    required: ({ way }) => (way === 'time' ? ['membershipId', 'startsAt'] : []),
    submit: async ({ way, assigneeId, teamId, departmentId, membershipId, startsAt, minutes }) => {
      const assignment = { assigneeId: assigneeId || null, teamId: teamId || null, departmentId: departmentId || null };
      const isNamed = Object.values(assignment).some((target) => target !== null);
      const body = {
        version,
        ...creation.body,
        ...(way === 'target' && isNamed && { assignment }),
        ...(way === 'time' && { start: { membershipId, startsAt: read({ startsAt }).startsAt, minutes: minutesOf(minutes) } }),
      };
      let work: string | null = null;
      await sendOnce([orgId, 'suggestion-approve', id, body], async (headers) => {
        const decided = await unwrap(api.POST('/api/v1/orgs/{orgId}/suggestions/{id}/approve', { params: { path: { orgId, id } }, headers, body }));
        work = decided.decision?.workOrder?.id ?? null;
      });
      await refresh();
      if (work) {
        await navigate(workOrderAddress(work));
      } else {
        // After a repeated try the page of the suggestion shows the way to the work.
        onClose();
      }
    },
  });
  const target = useTarget(form.set);
  const close = () => {
    // A refused approval can mean that the suggestion is not the one on the page any more.
    if (form.error) {
      void refresh();
    }

    onClose();
  };
  const { way } = form.values;
  return (
    <EditDialog
      title={t('suggestions.approve')} subtitle={t('suggestions.approveHelp')} error={form.error} isUnsaved={form.isUnsaved}
      isSaving={form.isPending} saveLabel={t('suggestions.approve')} form={formId} onReload={() => void refresh()} onClose={close}
    >
      <Unconfirmed error={form.error} />
      {isAboutTime(form.error) && <Text>{t('suggestions.otherTime')}</Text>}
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <RadioList label={t('suggestions.who')} value={way} onChange={(next) => form.set('way', next)}>
            {WAYS.map((one) => (
              <RadioListItem key={one} value={one} label={t(`suggestions.ways.${one}`)} description={t(`suggestions.waysHelp.${one}`)} />
            ))}
          </RadioList>
          {way === 'target' && <TargetFields target={target} field={form.field} site={facilityId} />}
          {way === 'time' && (
            <>
              {preview?.person && <Text color="secondary">{t('suggestions.proposedPerson')}</Text>}
              <BookingFields site={facilityId} timeZone={timeZone} field={form.field} watch={watch} />
            </>
          )}
          <CreationConditions creation={creation} error={form.error} />
        </VStack>
      </form>
    </EditDialog>
  );
}
