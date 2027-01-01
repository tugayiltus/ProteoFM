import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { RoleLines } from '../members/RoleLines';
import { InviteDialog } from './InviteDialog';
import { STATUS_COLORS, receiverOf, STATUSES, useInvitations, useRefreshInvitations, type InvitationItem } from './invitations';

/** The narrowest columns, in pixels. Wider ones keep the same ratio. On a phone the table scrolls inside its own frame. */
const ADDRESS_WIDTH = 200;
const ROLES_WIDTH = 200;
const TIME_WIDTH = 150;
const ACTIONS_WIDTH = 90;

type Receiver = Pick<InvitationItem, 'email' | 'phone'>;
type InvitationRow = InvitationItem & Record<string, unknown>;

const isOpen = ({ status }: InvitationItem) => status === 'Pending' || status === 'Expired';

/** Who is invited to the organization, and what became of it. */
export default function InvitationsPage() {
  const { t } = useTranslation();
  const orgId = useSignedIn().organization.id;
  const dates = useDates();
  const address = useAddressFilter();
  const status = STATUSES.find((name) => name === address.text('status')) ?? null;
  const { data, error } = useInvitations({ status, page: address.page, search: useDebounced(address.search) });
  const { data: locations, error: locationsError } = useLocationTree();
  const refresh = useRefreshInvitations();
  const [isInviting, setIsInviting] = useState(false);
  const [revoked, setRevoked] = useState<InvitationItem | null>(null);
  const [sentTo, setSentTo] = useState<Receiver | null>(null);
  const request = ({ id, version }: InvitationItem) => ({ params: { path: { orgId, id } }, body: { version } });
  const resend = useMutation({
    mutationFn: (item: InvitationItem) => unwrap(api.POST('/api/v1/orgs/{orgId}/invitations/{id}/resend', request(item))),
    onSuccess: (_answer, item) => setSentTo(item),
    onSettled: refresh,
  });
  const revoke = useMutation({
    mutationFn: (item: InvitationItem) => unwrap(api.POST('/api/v1/orgs/{orgId}/invitations/{id}/revoke', request(item))),
    onSettled: () => {
      setRevoked(null);
      return refresh();
    },
  });
  /** Takes away what the page says about the action before. */
  const startAgain = () => {
    setSentTo(null);
    resend.reset();
    revoke.reset();
  };
  const siteName = (id: string) => locations?.find((item) => item.id === id)?.name ?? '…';
  return (
    <Page
      title={t('invitations.title')}
      actions={(
        <Button
          label={t('invitations.add')}
          variant="primary"
          onClick={() => {
            startAgain();
            setIsInviting(true);
          }}
        />
      )}
    >
      <ProblemBanner error={resend.error ?? revoke.error} />
      {revoke.isSuccess && sentTo === null && <Done text={t('invitations.revoked')} />}
      {sentTo !== null && (
        <Done text={sentTo.phone ? t('invitations.sentByPhone', { phone: sentTo.phone }) : t('invitations.sent', { email: sentTo.email })} />
      )}
      <ListFrame
        address={address}
        searchLabel={t('invitations.search')}
        filters={(
          <Selector
            label={t('invitations.status')}
            value={status}
            placeholder={t('invitations.anyStatus')}
            options={STATUSES.map((value) => ({ value, label: t(`invitations.${value}`) }))}
            onChange={(value) => address.change('status', value)}
            hasClear
          />
        )}
        none={t('invitations.none')}
        isNoneForFilters
        error={error ?? locationsError}
        data={data}
      >
        <RecordTable<InvitationRow>
          aria-label={t('invitations.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'email',
              header: t('invitations.receiver'),
              width: proportional(ADDRESS_WIDTH, { minWidth: ADDRESS_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <Text weight="semibold">{receiverOf(item)}</Text>
                  {item.phone && item.email && <Text color="secondary">{item.email}</Text>}
                  <HStack><Badge variant={STATUS_COLORS[item.status]} label={t(`invitations.${item.status}`)} /></HStack>
                </VStack>
              ),
            },
            {
              key: 'grants',
              header: t('members.roles'),
              width: proportional(ROLES_WIDTH, { minWidth: ROLES_WIDTH }),
              renderCell: ({ grants }) => <RoleLines grants={grants} siteName={siteName} />,
            },
            {
              key: 'expiresAt',
              header: t('invitations.validUntil'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ expiresAt }) => <Text>{dates.dateTime(expiresAt)}</Text>,
            },
            {
              key: 'invitedBy',
              header: t('invitations.invitedBy'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ invitedBy }) => <Text>{invitedBy}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(ACTIONS_WIDTH, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => isOpen(item) && (
                <MoreMenu
                  label={t('people.actionsFor', { name: receiverOf(item) })}
                  items={[
                    {
                      label: t('invitations.resend'),
                      onClick: () => {
                        startAgain();
                        resend.mutate(item);
                      },
                    },
                    {
                      label: t('invitations.revoke'),
                      onClick: () => {
                        startAgain();
                        setRevoked(item);
                      },
                    },
                  ]}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      {isInviting && (
        <InviteDialog
          locations={locations ?? []}
          onSent={(receiver) => {
            setIsInviting(false);
            setSentTo(receiver);
          }}
          onClose={() => setIsInviting(false)}
        />
      )}
      <AlertDialog
        isOpen={revoked !== null}
        onOpenChange={() => setRevoked(null)}
        title={t('invitations.revoke')}
        description={revoked?.phone
          ? t('invitations.revokeByPhoneQuestion', { phone: revoked.phone })
          : t('invitations.revokeQuestion', { email: revoked?.email ?? '' })}
        actionLabel={t('invitations.revoke')}
        actionVariant="destructive"
        cancelLabel={t('common.cancel')}
        isActionLoading={revoke.isPending}
        onAction={() => revoked && revoke.mutate(revoked)}
      />
    </Page>
  );
}
