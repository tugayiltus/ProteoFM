import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isAllowed, isAllowedSomewhere } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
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
  const canManage = isAllowed(account, 'ManageMembers');
  return (
    <Page
      title={t('members.title')}
      actions={isAllowedSomewhere(account, 'AssignRoles') && <Button label={t('members.manageRoles')} href="/admin/roles" />}
    >
      <ProblemBanner error={access.error} />
      <MemberList
        label={t('members.title')}
        renderActions={(member) => canManage && (
          <Button
            label={t(member.isActive ? 'members.close' : 'members.open')}
            variant="ghost"
            onClick={() => (member.isActive ? setClosing(member) : access.mutate(member))}
          />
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
    </Page>
  );
}
