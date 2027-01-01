import { Button } from '@astryxdesign/core/Button';
import { Selector } from '@astryxdesign/core/Selector';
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
import { DeliveryDialog } from './DeliveryDialog';
import { DeliveryState } from './DeliveryState';
import { IntegrationTabs } from './IntegrationTabs';
import { CONNECTION_FILTER, DELIVERY_STATES, useAllConnections, useDeliveries, type DeliveryItem } from './integrations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const SHORT_WIDTH = 140;
const ACTION_WIDTH = 100;

type MessageRow = DeliveryItem & Record<string, unknown>;

/** The messages to the outside systems. */
export default function DeliveriesPage() {
  const { t } = useTranslation();
  const dates = useDates();
  const address = useAddressFilter();
  const state = oneOf(DELIVERY_STATES, address.text('state'));
  const { error: connectionsError } = useAllConnections();
  const { data, error } = useDeliveries({ state, connectorId: address.id(CONNECTION_FILTER), page: address.page });
  const [openId, setOpenId] = useState<string | null>(null);
  useFocusAfter(openId !== null);
  return (
    <Page title={t('integrations.outbox.title')}>
      <IntegrationTabs current="outbox" />
      <Text>{t('integrations.outbox.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('locations.state')}
              placeholder={t('members.anyState')}
              options={DELIVERY_STATES.map((value) => ({ value, label: t(`integrations.outbox.states.${value}`) }))}
              value={state}
              onChange={(value) => address.change('state', value)}
              hasClear
            />
            <ConnectionFilter address={address} />
          </>
        )}
        none={t('integrations.outbox.none')}
        isNoneForFilters
        error={error ?? connectionsError}
        data={data}
      >
        <RecordTable<MessageRow>
          aria-label={t('integrations.outbox.title')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'eventType',
              header: t('integrations.outbox.message'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ eventType }) => <Text>{t(`integrations.events.${eventType}`)}</Text>,
            },
            {
              key: 'state',
              header: t('locations.state'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <DeliveryState message={item} />,
            },
            {
              key: 'sourceSystem',
              header: t('integrations.system'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ sourceSystem }) => <Text>{sourceSystem}</Text>,
            },
            {
              key: 'createdAt',
              header: t('integrations.outbox.created'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dates.dateTime(createdAt)}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: ({ id, eventType, createdAt }) => (
                <Button
                  label={t('integrations.showOne', { name: `${t(`integrations.events.${eventType}`)}, ${dates.dateTime(createdAt)}` })}
                  variant="ghost"
                  size="sm"
                  onClick={() => setOpenId(id)}
                >
                  {t('integrations.show')}
                </Button>
              ),
            },
          ]}
        />
      </ListFrame>
      {openId !== null && <DeliveryDialog key={openId} id={openId} onClose={() => setOpenId(null)} />}
    </Page>
  );
}
