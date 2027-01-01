import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { oneOf } from '../assets/assets';
import { ConnectionFilter } from './ConnectionFilter';
import { EntryDialog } from './EntryDialog';
import { IntegrationTabs } from './IntegrationTabs';
import { CONNECTION_FILTER, INBOX_STATES, INBOX_TONES, useAllConnections, useEntries, type InboxItem } from './integrations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const SHORT_WIDTH = 140;
const ACTION_WIDTH = 100;
const WRITTEN = { overflowWrap: 'anywhere' } as const;

type EntryRow = InboxItem & Record<string, unknown>;

/** What the outside systems sent, and the queue of errors. */
export default function EventsPage() {
  const { t } = useTranslation();
  const dates = useDates();
  const address = useAddressFilter();
  const state = oneOf(INBOX_STATES, address.text('state'));
  const { error: connectionsError } = useAllConnections();
  const { data, error } = useEntries({ state, connectorId: address.id(CONNECTION_FILTER), page: address.page });
  const [openId, setOpenId] = useState<string | null>(null);
  useFocusAfter(openId !== null);
  return (
    <Page title={t('integrations.inbox.title')}>
      <IntegrationTabs current="inbox" />
      <Text>{t('integrations.inbox.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('locations.state')}
              placeholder={t('members.anyState')}
              options={INBOX_STATES.map((value) => ({ value, label: t(`integrations.inboxStates.${value}`) }))}
              value={state}
              onChange={(value) => address.change('state', value)}
              hasClear
            />
            <ConnectionFilter address={address} />
          </>
        )}
        none={t('integrations.inbox.none')}
        isNoneForFilters
        error={error ?? connectionsError}
        data={data}
      >
        <RecordTable<EntryRow>
          aria-label={t('integrations.inbox.title')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'key',
              header: t('integrations.compare.record'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ key, kind, externalVersion }) => (
                <VStack gap={0}>
                  <Text style={WRITTEN}>{key}</Text>
                  <Text type="supporting">
                    {t('integrations.inbox.versionOf', { kind: t(`integrations.kinds.${kind}`), version: externalVersion })}
                  </Text>
                </VStack>
              ),
            },
            {
              key: 'state',
              header: t('locations.state'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: (item) => <HStack><Badge variant={INBOX_TONES[item.state]} label={t(`integrations.inboxStates.${item.state}`)} /></HStack>,
            },
            {
              key: 'sourceSystem',
              header: t('integrations.system'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ sourceSystem }) => <Text>{sourceSystem}</Text>,
            },
            {
              key: 'facilityName',
              header: t('members.site'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ facilityName }) => <Text>{facilityName}</Text>,
            },
            {
              key: 'receivedAt',
              header: t('integrations.inbox.received'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ receivedAt }) => <Text>{dates.dateTime(receivedAt)}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: ({ id, key }) => (
                <Button label={t('integrations.showOne', { name: key })} variant="ghost" size="sm" onClick={() => setOpenId(id)}>
                  {t('integrations.show')}
                </Button>
              ),
            },
          ]}
        />
      </ListFrame>
      {openId !== null && <EntryDialog key={openId} id={openId} onClose={() => setOpenId(null)} />}
    </Page>
  );
}
