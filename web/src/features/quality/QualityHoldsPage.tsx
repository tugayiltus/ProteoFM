import { Badge } from '@astryxdesign/core/Badge';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { oneOf } from '../assets/assets';
import { SiteFilter } from '../reports/SiteFilter';
import { HOLD_COLORS, HOLD_STATES, holdAddress, useHolds, type QualityHoldItem } from './holds';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 140;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 170;

/** The batches that wait for a decision, the oldest first, and those that got one. */
export default function QualityHoldsPage() {
  const { t } = useTranslation();
  const { dateTimeIn } = useDates();
  const address = useAddressFilter();
  const state = oneOf(HOLD_STATES, address.text('status')) ?? 'Open';
  const { data, error } = useHolds({ state, site: address.id('site'), page: address.page });
  return (
    <Page title={t('nav.qualityHolds')}>
      <Text>{t('qualityHolds.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <Selector
              label={t('requests.status')}
              value={state}
              options={HOLD_STATES.map((value) => ({ value, label: t(`qualityHolds.state.${value}`) }))}
              onChange={(value) => address.change('status', value)}
            />
            <SiteFilter address={address} rights={['ViewWorkOrders']} />
          </>
        )}
        none={t('qualityHolds.none')}
        error={error}
        data={data}
      >
        <RecordTable<QualityHoldItem & Record<string, unknown>>
          aria-label={t('nav.qualityHolds')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'batch', header: t('qualityHolds.batch'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id, batch, product }) => (
                <VStack gap={0}>
                  <Link href={holdAddress(id)}>{batch ?? t('qualityHolds.noBatch')}</Link>
                  {product && <Text type="supporting" color="secondary">{product}</Text>}
                </VStack>
              ),
            },
            {
              key: 'state', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: (hold) => <Badge variant={HOLD_COLORS[hold.state]} label={t(`qualityHolds.state.${hold.state}`)} />,
            },
            {
              key: 'isolation', header: t('qualityHolds.isolation'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ isolation }) => <Text>{isolation?.place ?? t('qualityHolds.notConfirmed')}</Text>,
            },
            { key: 'facilityName', header: t('members.site'), width: proportional(1, { minWidth: CELL_WIDTH }) },
            {
              key: 'openedAt', header: t('qualityHolds.since'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ timeZone, openedAt }) => <Text>{dateTimeIn(timeZone, openedAt)}</Text>,
            },
          ]}
        />
      </ListFrame>
    </Page>
  );
}
