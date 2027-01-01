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
import { IntegrationTabs } from './IntegrationTabs';
import { ReviewDialog } from './ReviewDialog';
import { OurNumber, TheirNumber } from './ReviewNumbers';
import { REVIEW_STATES, REVIEW_TONES, useReviews, type SkuReviewItem } from './integrations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TEXT_WIDTH = 180;
const SHORT_WIDTH = 140;
const ACTION_WIDTH = 115;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 185;

type ReviewRow = SkuReviewItem & Record<string, unknown>;

/** The numbers of outside systems that a person has to look at. */
export default function ReviewsPage() {
  const { t } = useTranslation();
  const dates = useDates();
  const address = useAddressFilter();
  const state = oneOf(REVIEW_STATES, address.text('state'));
  const { data, error } = useReviews(state, address.page);
  const [open, setOpen] = useState<SkuReviewItem | null>(null);
  useFocusAfter(open !== null);
  return (
    <Page title={t('integrations.reviews.title')}>
      <IntegrationTabs current="reviews" />
      <Text>{t('integrations.reviews.help')}</Text>
      <ListFrame
        address={address}
        filters={(
          <Selector
            label={t('locations.state')}
            placeholder={t('members.anyState')}
            options={REVIEW_STATES.map((value) => ({ value, label: t(`integrations.reviews.states.${value}`) }))}
            value={state}
            onChange={(value) => address.change('state', value)}
            hasClear
          />
        )}
        none={t('integrations.reviews.none')}
        isNoneForFilters
        error={error}
        data={data}
      >
        <RecordTable<ReviewRow>
          aria-label={t('integrations.reviews.title')}
          idKey="id"
          data={data?.items.map((item) => ({ ...item })) ?? []}
          columns={[
            {
              key: 'outsideCode',
              header: t('integrations.reviews.theirs'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <TheirNumber review={item} />,
            },
            {
              key: 'partSku',
              header: t('integrations.reviews.ours'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: (item) => <OurNumber review={item} />,
            },
            {
              key: 'reason',
              header: t('integrations.reviews.reason'),
              width: proportional(1, { minWidth: TEXT_WIDTH }),
              renderCell: ({ reason }) => <Text>{t(`integrations.reviews.reasons.${reason}`)}</Text>,
            },
            {
              key: 'state',
              header: t('locations.state'),
              width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: (item) => <HStack><Badge variant={REVIEW_TONES[item.state]} label={t(`integrations.reviews.states.${item.state}`)} /></HStack>,
            },
            {
              key: 'sourceSystem',
              header: t('integrations.system'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ sourceSystem, vendorName }) => (
                <VStack gap={0}>
                  <Text>{sourceSystem}</Text>
                  {vendorName && <Text type="supporting">{vendorName}</Text>}
                </VStack>
              ),
            },
            {
              key: 'seenAt',
              header: t('integrations.reviews.seen'),
              width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ seenAt }) => <Text>{dates.dateTime(seenAt)}</Text>,
            },
            {
              key: 'actions',
              header: t('members.actions'),
              width: proportional(1, { minWidth: ACTION_WIDTH }),
              renderCell: (item) => (
                <Button label={t('integrations.showOne', { name: item.outsideCode })} variant="ghost" size="sm" onClick={() => setOpen(item)}>
                  {t('integrations.show')}
                </Button>
              ),
            },
          ]}
        />
      </ListFrame>
      {open && <ReviewDialog key={open.id} opened={open} onClose={() => setOpen(null)} />}
    </Page>
  );
}
