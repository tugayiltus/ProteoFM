import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { RoleLines } from '../members/RoleLines';
import { LINK_COLORS, useJoinLinks, useJoinMailLimit, useRefreshJoining, type JoinLinkItem } from './joining';

const ROLE_WIDTH = 220;
const TIME_WIDTH = 150;
const USES_WIDTH = 100;
const ACTIONS_WIDTH = 90;

type LinkRow = JoinLinkItem & Record<string, unknown>;

/** The shared links. Their codes are not here: the server does not know them any more. */
export function JoinLinks({ siteName }: { siteName: (id: string) => string }) {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const dates = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useJoinLinks(page);
  const limit = useJoinMailLimit();
  const refresh = useRefreshJoining();
  const [revoked, setRevoked] = useState<JoinLinkItem | null>(null);
  const revoke = useMutation({
    mutationFn: ({ id, version }: JoinLinkItem) => unwrap(api.POST('/api/v1/orgs/{orgId}/join-links/{id}/revoke', {
      params: { path: { orgId, id } }, body: { version },
    })),
    onSettled: () => {
      setRevoked(null);
      return refresh();
    },
  });
  return (
    <VStack gap={4}>
      <Heading level={2}>{t('join.links')}</Heading>
      <ProblemBanner error={error ?? limit.error ?? revoke.error} />
      {revoke.isSuccess && <Done text={t('join.linkRevoked')} />}
      {limit.data?.isReached && <Banner status="warning" container="card" title={t('join.mailLimit')} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <EmptyState title={t('join.noLinks')} />}
      {data && data.items.length > 0 && (
        <RecordTable<LinkRow>
          aria-label={t('join.links')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'role',
              header: t('join.role'),
              width: proportional(ROLE_WIDTH, { minWidth: ROLE_WIDTH }),
              renderCell: ({ role, facilityId, status }) => (
                <VStack gap={0}>
                  <RoleLines grants={[{ role, facilityId }]} siteName={siteName} />
                  <HStack><Badge variant={LINK_COLORS[status]} label={t(`join.${status}`)} /></HStack>
                </VStack>
              ),
            },
            {
              key: 'expiresAt',
              header: t('join.validUntil'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ expiresAt }) => <Text>{dates.dateTime(expiresAt)}</Text>,
            },
            {
              key: 'uses',
              header: t('join.uses'),
              width: proportional(USES_WIDTH, { minWidth: USES_WIDTH }),
              renderCell: ({ uses, maxUses }) => <Text>{t('join.usesOf', { uses, maxUses })}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(ACTIONS_WIDTH, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => item.status === 'Active' && (
                <MoreMenu
                  label={t('join.actionsForLink', { site: siteName(item.facilityId), role: t(`members.${item.role}`) })}
                  items={[{
                    label: t('join.revoke'),
                    onClick: () => {
                      revoke.reset();
                      setRevoked(item);
                    },
                  }]}
                />
              ),
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('join.links')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
      <AlertDialog
        isOpen={revoked !== null}
        onOpenChange={() => setRevoked(null)}
        title={t('join.revoke')}
        description={t('join.revokeQuestion')}
        actionLabel={t('join.revoke')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={revoke.isPending}
        onAction={() => revoked && revoke.mutate(revoked)}
      />
    </VStack>
  );
}
