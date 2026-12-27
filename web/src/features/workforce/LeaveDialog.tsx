import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { AssignAgainDialog, type PlannedPiece } from './AssignAgain';
import { LeaveConflicts } from './LeaveConflicts';
import { LeaveStatusBadge } from './LeaveStatusBadge';
import { useLeaveImpact, useRefreshWorkforce, useSendWorkforce, type LeaveItem } from './workforce';

/** What a leave touches, and the decision. After it the dialog stays open, because the work of these days still needs a person. */
export function LeaveDialog({ leave: { id, name }, timeZone, onClose }: { leave: LeaveItem; timeZone: string; onClose: () => void }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const orgId = useOrgId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const { data, error } = useLeaveImpact(id);
  const [done, setDone] = useState<string | null>(null);
  const [open, setOpen] = useState<PlannedPiece | null>(null);
  const decide = useMutation({
    mutationFn: async ({ version, isApproved }: { version: number; isApproved: boolean }) => {
      const body = { version, isApproved };
      await send(['leave-decision', orgId, id, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/leave-requests/{id}/decision', { params: { path: { orgId, id } }, headers, body }))
      ));
      setDone(t(isApproved ? 'workforce.leaveApproved' : 'workforce.leaveRejected', { name }));
    },
  });
  // A decision takes its buttons away, and work that moved away takes its own.
  const content = useRef<HTMLElement>(null);
  useFocusAfter(decide.isPending || open !== null, content);
  const leave = data?.leave;
  const isWaiting = leave?.status === 'Waiting';
  // The question of the rejection shows its own error.
  const approvalError = decide.variables?.isApproved ? decide.error : null;
  return (
    <EditDialog
      title={t('workforce.leaveOf', { name })}
      {...(leave && { subtitle: t('workforce.fromTo', { from: day(leave.firstDay), to: day(leave.lastDay) }) })}
      error={approvalError}
      isUnsaved={false}
      isSaving={decide.isPending}
      saveLabel={t('approvals.approve')}
      {...(isWaiting && { onSave: () => decide.mutate({ version: leave.version, isApproved: true }) })}
      onReload={() => void refresh()}
      isKept
      onClose={onClose}
    >
      <Unconfirmed error={approvalError} />
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {done && <Done text={done} />}
      {leave && (
        <VStack ref={content} role="group" aria-label={t('workforce.leaveOf', { name })} tabIndex={-1} gap={4}>
          <HStack><LeaveStatusBadge status={leave.status} /></HStack>
          {isWaiting && <Text color="secondary">{t('workforce.decisionHelp')}</Text>}
          <LeaveConflicts impact={data} timeZone={timeZone} onOpen={setOpen} />
          {isWaiting && (
            <HStack>
              <ConfirmButton
                label={t('approvals.reject')}
                question={t('workforce.rejectHelp', { name })}
                onConfirm={() => decide.mutateAsync({ version: leave.version, isApproved: false })}
                isRepeatable
              />
            </HStack>
          )}
        </VStack>
      )}
      {open && <AssignAgainDialog piece={open} onDone={setDone} onClose={() => setOpen(null)} />}
    </EditDialog>
  );
}
