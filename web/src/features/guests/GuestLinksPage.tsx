import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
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
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { placeName } from '../assets/assets';
import { NewLink } from '../joining/NewLink';
import { useLocationTree } from '../locations/locations';
import { CreateGuestLinkDialog } from './CreateGuestLinkDialog';
import { useGuestLinks, useRefreshGuestLinks, type CreatedGuestLink, type GuestLinkItem } from './guests';

const PLACE_WIDTH = 220;
const TIME_WIDTH = 150;
const COUNT_WIDTH = 100;
const ACTIONS_WIDTH = 90;

type LinkRow = GuestLinkItem & Record<string, unknown>;

/** The links and labels with which people without an account can send requests. Their codes are not here: the server does not know them any more. */
export default function GuestLinksPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const dates = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useGuestLinks(page);
  const { data: locations, error: unread } = useLocationTree();
  const refresh = useRefreshGuestLinks();
  const [isCreating, setIsCreating] = useState(false);
  const [created, setCreated] = useState<CreatedGuestLink | null>(null);
  const [revoked, setRevoked] = useState<GuestLinkItem | null>(null);
  const revoke = useMutation({
    mutationFn: ({ id, version }: GuestLinkItem) => unwrap(api.POST('/api/v1/orgs/{orgId}/guest-links/{id}/revoke', {
      params: { path: { orgId, id } }, body: { version },
    })),
    onSettled: () => {
      setRevoked(null);
      return refresh();
    },
  });
  useFocusAfter(revoke.isPending);
  const sites = (locations ?? [])
    .filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageLocations', id))
    .map((item) => namedOption(t, item));
  return (
    <Page
      title={t('guests.links')}
      actions={(
        <Button
          label={t('guests.addLink')}
          variant="primary"
          isDisabled={!locations}
          onClick={() => {
            setCreated(null);
            setIsCreating(true);
          }}
        />
      )}
    >
      <Text>{t('guests.linksHelp')}</Text>
      {created && <NewLink created={created} help={t('guests.labelHelp')} onClose={() => setCreated(null)} />}
      <ProblemBanner error={error ?? unread ?? revoke.error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <EmptyState title={t('guests.none')} />}
      {data && data.items.length > 0 && (
        <RecordTable<LinkRow>
          aria-label={t('guests.links')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'place',
              header: t('guests.place'),
              width: proportional(PLACE_WIDTH, { minWidth: PLACE_WIDTH }),
              renderCell: ({ place, status }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{placeName(place)}</Text>
                  <HStack><Badge label={t(`join.${status}`)} /></HStack>
                </VStack>
              ),
            },
            {
              key: 'services',
              header: t('guests.services'),
              width: proportional(PLACE_WIDTH, { minWidth: PLACE_WIDTH }),
              renderCell: ({ services }) => <Text>{services.map(({ name }) => name).join(', ')}</Text>,
            },
            {
              key: 'expiresAt',
              header: t('guests.validUntil'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ expiresAt }) => <Text>{expiresAt ? dates.dateTime(expiresAt) : t('guests.always')}</Text>,
            },
            {
              key: 'requests',
              header: t('guests.requests'),
              width: proportional(COUNT_WIDTH, { minWidth: COUNT_WIDTH }),
              renderCell: ({ requests }) => <Text>{requests}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(ACTIONS_WIDTH, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => item.status === 'Active' && (
                <MoreMenu
                  label={t('guests.actions', { place: placeName(item.place) })}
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
        <Pagination label={t('guests.links')} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
      {isCreating && locations && (
        <CreateGuestLinkDialog
          sites={sites}
          locations={locations}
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
        description={t('guests.revokeQuestion')}
        actionLabel={t('join.revoke')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={revoke.isPending}
        onAction={() => revoked && revoke.mutate(revoked)}
      />
    </Page>
  );
}
