import { Badge } from '@astryxdesign/core/Badge';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { DecideDialog } from './DecideDialog';
import { RequestResult } from './RequestResult';
import { DATA_STATUSES, useDataRequests, type DataRequest } from './personalData';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const PERSON_WIDTH = 200;
const REQUEST_WIDTH = 220;
const RESULT_WIDTH = 240;
const ACTIONS_WIDTH = 90;

type Row = DataRequest & Record<string, unknown>;
interface Decision { item: DataRequest; isApproval: boolean }

/** The requests of people about their data in this organization, and the decisions about them. */
export default function DataRequestsPage() {
  const { t } = useTranslation();
  const dates = useDates();
  const address = useAddressFilter();
  const status = DATA_STATUSES.find((name) => name === address.text('status')) ?? null;
  const { data, error } = useDataRequests({ status, page: address.page });
  const [asked, setAsked] = useState<Decision | null>(null);
  const [decided, setDecided] = useState<Decision | null>(null);
  const ask = (decision: Decision) => {
    setDecided(null);
    setAsked(decision);
  };
  return (
    <Page title={t('personalData.adminTitle')}>
      <Text color="secondary">{t('personalData.adminHelp')}</Text>
      {decided && (
        <Done text={t(decided.isApproval ? 'personalData.approved' : 'personalData.rejected', { name: decided.item.displayName })} />
      )}
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('personalData.status')}
            value={status}
            placeholder={t('personalData.anyStatus')}
            options={DATA_STATUSES.map((value) => ({ value, label: t(`personalData.${value}`) }))}
            onChange={(value) => address.change('status', value)}
            hasClear
          />
        )}
        none={t('personalData.none')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('personalData.adminTitle')}
          data={data?.items ?? []}
          idKey="id"
          columns={[
            {
              key: 'displayName',
              header: t('personalData.person'),
              width: proportional(PERSON_WIDTH, { minWidth: PERSON_WIDTH }),
              renderCell: ({ displayName, email, isMember }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{displayName}</Text>
                  {email && <Text color="secondary">{email}</Text>}
                  {!isMember && <HStack><Badge label={t('personalData.formerMember')} /></HStack>}
                </VStack>
              ),
            },
            {
              key: 'kind',
              header: t('personalData.request'),
              width: proportional(REQUEST_WIDTH, { minWidth: REQUEST_WIDTH }),
              renderCell: ({ kind, details, createdAt }) => (
                <VStack gap={0}>
                  <Text weight="semibold">{t(`personalData.${kind}`)}</Text>
                  <Text color="secondary">{dates.dateTime(createdAt)}</Text>
                  {details && <Text>{details}</Text>}
                </VStack>
              ),
            },
            {
              key: 'status',
              header: t('personalData.result'),
              width: proportional(RESULT_WIDTH, { minWidth: RESULT_WIDTH }),
              renderCell: (item) => (
                <VStack gap={1}>
                  <RequestResult request={item} />
                  {item.decidedByName && <Text color="secondary">{t('personalData.decidedBy', { name: item.decidedByName })}</Text>}
                  {item.isOwn && item.status === 'Open' && <Text color="secondary">{t('personalData.own')}</Text>}
                </VStack>
              ),
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(ACTIONS_WIDTH, { minWidth: ACTIONS_WIDTH }),
              renderCell: (item) => item.status === 'Open' && !item.isOwn && (
                <MoreMenu
                  label={t('people.actionsFor', { name: item.displayName })}
                  items={[
                    { label: t('personalData.approve'), onClick: () => ask({ item, isApproval: true }) },
                    { label: t('personalData.reject'), onClick: () => ask({ item, isApproval: false }) },
                  ]}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      {asked && (
        <DecideDialog
          item={asked.item}
          isApproval={asked.isApproval}
          onDecided={() => {
            setDecided(asked);
            setAsked(null);
          }}
          onClose={() => setAsked(null)}
        />
      )}
    </Page>
  );
}
