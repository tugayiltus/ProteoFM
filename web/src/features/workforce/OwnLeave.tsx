import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDay } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { useOrgId } from '../assets/assets';
import { LeaveStatusBadge } from './LeaveStatusBadge';
import { useMoments } from './useMoments';
import { useOwnLeave, useSendWorkforce, type LeaveItem } from './workforce';

const DAYS = ['firstDay', 'lastDay'] as const;

/** The leave of the signed-in person. Nobody is asked for a reason. */
export function OwnLeave({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const day = useDay();
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const { data, error } = useOwnLeave(address.page);
  // There is no clock time here. A day that cannot be read still stops the form.
  const { watch, read } = useMoments([], useSignedIn().organization.timeZone);
  const form = useForm({
    initial: { firstDay: '', lastDay: '' },
    required: DAYS,
    submit: async (body) => {
      read({});
      await send(['leave', orgId, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/leave-requests', { params: { path: { orgId } }, headers, body }))
      ));
      form.clear();
    },
  });
  const cancel = useMutation({
    mutationFn: ({ id, version }: LeaveItem) => send(['leave-cancel', orgId, id, version], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/leave-requests/{id}/cancel', { params: { path: { orgId, id } }, headers, body: { version } }))
    )),
  });
  // A cancelled leave loses its button.
  const heading = useRef<HTMLHeadingElement>(null);
  useFocusAfter(cancel.isPending, heading);
  return (
    <SettingsGroup title={t('workforce.ownLeave')} help={t('workforce.ownLeaveHelp')} headingRef={heading}>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={form.error} />
      <Unconfirmed error={form.error} />
      {form.isDone && <Done text={t('workforce.leaveAsked')} />}
      <form {...form.formProps}>
        <VStack gap={4}>
          {DAYS.map((name) => <DayInput key={name} label={t(`workforce.${name}`)} input={form.field(name)} onEntryErrorChange={watch(name)} />)}
          <HStack><Button type="submit" variant="primary" label={t('workforce.askLeave')} isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
      <ListFrame address={address} none={t('workforce.noOwnLeave')} error={error} data={data}>
        <List aria-label={t('workforce.ownLeave')} hasDividers>
          {(data?.items ?? []).map((leave) => {
            const days = { from: day(leave.firstDay), to: day(leave.lastDay) };
            return (
              <ListItem
                key={leave.id}
                label={t('workforce.fromTo', days)}
                description={(
                  <VStack gap={1}>
                    <HStack><LeaveStatusBadge status={leave.status} /></HStack>
                    {(leave.status === 'Waiting' || leave.status === 'Approved') && (
                      <ConfirmButton
                        label={t('workforce.cancelLeave', days)}
                        question={t(`workforce.cancelLeaveHelp.${leave.status}`)}
                        onConfirm={() => cancel.mutateAsync(leave)}
                        isRepeatable
                      />
                    )}
                  </VStack>
                )}
              />
            );
          })}
        </List>
      </ListFrame>
    </SettingsGroup>
  );
}
