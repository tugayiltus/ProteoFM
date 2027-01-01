import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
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
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { NewLink } from '../joining/NewLink';
import { LinkOpenings } from './LinkOpenings';
import { NewResultLinkDialog } from './NewResultLinkDialog';
import { LINK_COLORS, useRefreshResultLinks, useResultLinks, type CreatedResultLink, type ResultLinkItem } from './results';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 220;
const CELL_WIDTH = 140;
const ACTIONS_WIDTH = 90;

/** Who outside of the organization may read this result, until when, and how often it was opened. */
export function ResultLinks({ inspectionId }: { inspectionId: string }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const { dateTime } = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useResultLinks(inspectionId, page);
  const refresh = useRefreshResultLinks();
  const [isCreating, setIsCreating] = useState(false);
  const [created, setCreated] = useState<CreatedResultLink | null>(null);
  const [revoked, setRevoked] = useState<ResultLinkItem | null>(null);
  const [opened, setOpened] = useState<ResultLinkItem | null>(null);
  const revoke = useMutation({
    mutationFn: ({ id, version }: ResultLinkItem) => unwrap(api.POST('/api/v1/orgs/{orgId}/result-links/{id}/revoke', {
      params: { path: { orgId, id } }, body: { version },
    })),
    onSettled: () => {
      setRevoked(null);
      return refresh();
    },
  });
  useFocusAfter(revoke.isPending);
  useFocusAfter(opened !== null);
  return (
    <>
      <SettingsGroup title={t('resultLinks.title')} help={t('resultLinks.help')}>
        <HStack>
          <Button
            label={t('resultLinks.add')}
            onClick={() => {
              setCreated(null);
              setIsCreating(true);
            }}
          />
        </HStack>
        {created && <NewLink created={{ address: created.address }} help={t('resultLinks.passOn')} onClose={() => setCreated(null)} />}
        <ProblemBanner error={error ?? revoke.error} />
        {!data && !error && <Spinner label={t('common.loading')} />}
        {data?.total === 0 && <Text color="secondary">{t('resultLinks.none')}</Text>}
        {data && data.items.length > 0 && (
          <RecordTable<ResultLinkItem & Record<string, unknown>>
            aria-label={t('resultLinks.title')}
            data={data.items}
            idKey="id"
            columns={[
              {
                key: 'recipientName', header: t('resultLinks.recipient'), width: proportional(2, { minWidth: NAME_WIDTH }),
                renderCell: ({ recipientName, recipientEmail, status }) => (
                  <VStack gap={0}>
                    <Text weight="semibold">{recipientName}</Text>
                    <Text type="supporting" color="secondary">{recipientEmail}</Text>
                    <HStack><Badge variant={LINK_COLORS[status]} label={t(`join.${status}`)} /></HStack>
                  </VStack>
                ),
              },
              {
                key: 'expiresAt', header: t('join.validUntil'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ expiresAt }) => <Text>{dateTime(expiresAt)}</Text>,
              },
              {
                key: 'openings', header: t('resultLinks.openings'), width: proportional(1, { minWidth: CELL_WIDTH }),
                renderCell: ({ openings, lastOpenedAt }) => (
                  <VStack gap={0}>
                    <Text>{openings}</Text>
                    {lastOpenedAt && <Text type="supporting" color="secondary">{t('resultLinks.last', { time: dateTime(lastOpenedAt) })}</Text>}
                  </VStack>
                ),
              },
              {
                key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
                renderCell: (link) => (
                  <MoreMenu
                    label={t('resultLinks.actions', { name: link.recipientName })}
                    items={[
                      { label: t('resultLinks.showOpenings'), onClick: () => setOpened(link) },
                      ...(link.status === 'Active' ? [{
                        label: t('join.revoke'),
                        onClick: () => {
                          revoke.reset();
                          setRevoked(link);
                        },
                      }] : []),
                    ]}
                  />
                ),
              },
            ]}
          />
        )}
        {data && data.total > PAGE_SIZE && (
          <Pagination label={t('resultLinks.title')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
        )}
        {opened && <LinkOpenings key={opened.id} link={opened} onClose={() => setOpened(null)} />}
      </SettingsGroup>
      {isCreating && (
        <NewResultLinkDialog
          inspectionId={inspectionId}
          onCreated={(link) => {
            setCreated(link);
            setIsCreating(false);
          }}
          onClose={() => setIsCreating(false)}
        />
      )}
      <AlertDialog
        isOpen={revoked !== null}
        onOpenChange={() => setRevoked(null)}
        title={t('join.revoke')}
        description={t('resultLinks.revokeQuestion', { name: revoked?.recipientName ?? '' })}
        actionLabel={t('join.revoke')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={revoke.isPending}
        onAction={() => revoked && revoke.mutate(revoked)}
      />
    </>
  );
}
