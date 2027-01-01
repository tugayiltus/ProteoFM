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
import { isAllowedIn } from '../../api/session';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useDebounced } from '../../shell/useDebounced';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { RoleLines } from '../members/RoleLines';
import { CreateLinkDialog } from './CreateLinkDialog';
import { JoinLinks } from './JoinLinks';
import { NewLink } from './NewLink';
import { REQUEST_COLORS, REQUEST_STATUSES, useJoinRequests, useRefreshJoining, type CreatedJoinLink, type JoinRequestItem } from './joining';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const PERSON_WIDTH = 220;
const ROLE_WIDTH = 200;
const TIME_WIDTH = 150;
const ACTIONS_WIDTH = 90;

type RequestRow = JoinRequestItem & Record<string, unknown>;
interface Decision { item: JoinRequestItem; isApproval: boolean }

/** Who asks to join, and the links with which people ask. */
export default function JoinRequestsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = account.organization.id;
  const dates = useDates();
  const address = useAddressFilter();
  const status = REQUEST_STATUSES.find((name) => name === address.text('status')) ?? null;
  const { data, error } = useJoinRequests({ status, page: address.page, search: useDebounced(address.search) });
  const { data: locations, error: locationsError } = useLocationTree();
  const refresh = useRefreshJoining();
  const [isCreating, setIsCreating] = useState(false);
  const [created, setCreated] = useState<CreatedJoinLink | null>(null);
  const [asked, setAsked] = useState<Decision | null>(null);
  const decide = useMutation({
    mutationFn: ({ item: { id, version }, isApproval }: Decision) => {
      const request = { params: { path: { orgId, id } }, body: { version } };
      return isApproval
        ? unwrap(api.POST('/api/v1/orgs/{orgId}/join-requests/{id}/approve', request))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/join-requests/{id}/reject', request));
    },
    onSettled: () => {
      setAsked(null);
      return refresh();
    },
  });
  const ask = (decision: Decision) => {
    decide.reset();
    setAsked(decision);
  };
  const siteName = (id: string) => locations?.find((item) => item.id === id)?.name ?? '…';
  const sites = (locations ?? [])
    .filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'AssignRoles', id))
    .map((item) => namedOption(t, item));
  const action = asked?.isApproval ? t('join.approve') : t('join.reject');
  const question = asked && {
    name: asked.item.displayName, role: t(`members.${asked.item.role}`), site: siteName(asked.item.facilityId),
  };
  return (
    <Page
      title={t('join.title')}
      actions={(
        <Button
          label={t('join.addLink')}
          variant="primary"
          isDisabled={!locations}
          onClick={() => {
            setCreated(null);
            setIsCreating(true);
          }}
        />
      )}
    >
      {created && <NewLink created={created} onClose={() => setCreated(null)} />}
      <ProblemBanner error={decide.error} />
      {decide.isSuccess && (
        <Done text={t(decide.variables.isApproval ? 'join.approved' : 'join.rejected', { name: decide.variables.item.displayName })} />
      )}
      <ListFrame
        address={address}
        searchLabel={t('join.search')}
        filters={(
          <Selector
            label={t('join.status')}
            value={status}
            placeholder={t('join.anyStatus')}
            options={REQUEST_STATUSES.map((value) => ({ value, label: t(`join.${value}`) }))}
            onChange={(value) => address.change('status', value)}
            hasClear
          />
        )}
        none={t('join.none')}
        isNoneForFilters
        error={error ?? locationsError}
        data={data}
      >
        <RecordTable<RequestRow>
          aria-label={t('join.title')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'displayName',
              header: t('join.person'),
              width: proportional(PERSON_WIDTH, { minWidth: PERSON_WIDTH }),
              renderCell: (item) => (
                <VStack gap={0}>
                  <Text weight="semibold">{item.displayName}</Text>
                  <Text color="secondary">{item.email}</Text>
                  {item.phone && <Text color="secondary">{item.phone}</Text>}
                  <HStack><Badge variant={REQUEST_COLORS[item.status]} label={t(`join.${item.status}`)} /></HStack>
                </VStack>
              ),
            },
            {
              key: 'role',
              header: t('join.asksFor'),
              width: proportional(ROLE_WIDTH, { minWidth: ROLE_WIDTH }),
              renderCell: ({ role, facilityId }) => <RoleLines grants={[{ role, facilityId }]} siteName={siteName} />,
            },
            {
              key: 'createdAt',
              header: t('join.askedAt'),
              width: proportional(TIME_WIDTH, { minWidth: TIME_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dates.dateTime(createdAt)}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(ACTIONS_WIDTH, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => item.status === 'Pending' && (
                <MoreMenu
                  label={t('people.actionsFor', { name: item.displayName })}
                  items={[
                    { label: t('join.approve'), onClick: () => ask({ item, isApproval: true }) },
                    { label: t('join.reject'), onClick: () => ask({ item, isApproval: false }) },
                  ]}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      <JoinLinks siteName={siteName} />
      {isCreating && (
        <CreateLinkDialog
          sites={sites}
          onCreated={(link) => {
            setIsCreating(false);
            setCreated(link);
          }}
          onClose={() => setIsCreating(false)}
        />
      )}
      <AlertDialog
        isOpen={asked !== null}
        onOpenChange={() => setAsked(null)}
        title={action}
        description={question ? t(asked.isApproval ? 'join.approveQuestion' : 'join.rejectQuestion', question) : ''}
        actionLabel={action}
        actionVariant={asked?.isApproval ? 'primary' : 'destructive'}
        cancelLabel={t('common.cancel')}
        isActionLoading={decide.isPending}
        onAction={() => asked && decide.mutate(asked)}
      />
    </Page>
  );
}
