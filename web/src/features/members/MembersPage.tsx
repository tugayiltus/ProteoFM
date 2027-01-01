import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { sendOnce } from '../../api/sendOnce';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useSignedIn } from '../../shell/useSignedIn';
import { MemberList } from './MemberList';
import { useRefreshMembers, type MemberItem } from './members';

/** Who belongs to the organization, and whether the access of a person is open. */
export default function MembersPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const refresh = useRefreshMembers();
  const [closing, setClosing] = useState<MemberItem | null>(null);
  const access = useMutation({
    mutationFn: ({ id, version, isActive }: MemberItem) => {
      const request = { params: { path: { orgId: account.organization.id, id } }, body: { version } };
      return unwrap(isActive
        ? api.POST('/api/v1/orgs/{orgId}/members/{id}/deactivate', request)
        : api.POST('/api/v1/orgs/{orgId}/members/{id}/activate', request));
    },
    onSettled: () => {
      setClosing(null);
      return refresh();
    },
  });
  const [successor, setSuccessor] = useState<MemberItem | null>(null);
  const handover = useMutation({
    mutationFn: ({ id, version }: MemberItem) => sendOnce(['handover', account.organization.id, id, version], (headers) =>
      unwrap(api.POST('/api/v1/orgs/{orgId}/members/{id}/hand-over', {
        params: { path: { orgId: account.organization.id, id } }, body: { version }, headers,
      }))),
    onSettled: () => {
      setSuccessor(null);
      return refresh();
    },
  });
  const canManage = isAllowed(account, 'ManageMembers');
  const canHandOver = isAllowed(account, 'AssignRoles');
  const named = (action: string, { displayName }: MemberItem) => t('common.actionFor', { action, name: displayName });
  return (
    <Page
      title={t('members.title')}
      actions={isAllowedSomewhere(account, 'AssignRoles') && (
        <HStack gap={2} wrap="wrap">
          <Button label={t('invitations.title')} href="/admin/invitations" />
          <Button label={t('members.manageRoles')} href="/admin/roles" />
        </HStack>
      )}
    >
      <ProblemBanner error={access.error ?? handover.error} />
      <Unconfirmed error={handover.error} />
      {access.isSuccess && <Done text={t(access.variables.isActive ? 'members.closed' : 'members.opened', { name: access.variables.displayName })} />}
      {handover.isSuccess && <Done text={t('members.handedOver', { name: handover.variables.displayName })} />}
      <MemberList
        label={t('members.title')}
        renderActions={(member) => (
          <HStack gap={1} wrap="wrap">
            {canManage && member.userId !== account.user.id && (
              <Button
                label={named(t(member.isActive ? 'members.close' : 'members.open'), member)}
                variant="ghost"
                onClick={() => (member.isActive ? setClosing(member) : access.mutate(member))}
              >
                {t(member.isActive ? 'members.close' : 'members.open')}
              </Button>
            )}
            {member.userId === account.user.id && (
              <Button label={t('personalData.leave', { name: account.organization.name })} variant="ghost" href="/profile/data" />
            )}
            {canHandOver && member.isActive && member.userId !== account.user.id && (
              <Button label={named(t('members.handOver'), member)} variant="ghost" onClick={() => setSuccessor(member)}>{t('members.handOver')}</Button>
            )}
          </HStack>
        )}
      />
      <AlertDialog
        isOpen={closing !== null}
        onOpenChange={() => setClosing(null)}
        title={t('members.close')}
        description={t('members.closeQuestion', { name: closing?.displayName ?? '' })}
        actionLabel={t('members.close')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={access.isPending}
        onAction={() => closing && access.mutate(closing)}
      />
      <AlertDialog
        isOpen={successor !== null}
        onOpenChange={() => setSuccessor(null)}
        title={t('members.handOver')}
        description={t('members.handOverQuestion', { name: successor?.displayName ?? '' })}
        actionLabel={t('members.handOver')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={handover.isPending}
        onAction={() => successor && handover.mutate(successor)}
      />
    </Page>
  );
}
