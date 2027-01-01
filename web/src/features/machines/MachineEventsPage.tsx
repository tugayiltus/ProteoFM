import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isAllowedIn } from '../../api/session';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { assetAddress } from '../assets/assets';
import { useLocationTree } from '../locations/locations';
import { SiteFilter } from '../reports/SiteFilter';
import { ReviewDialog } from './ReviewDialog';
import { useMachineEvents, type MachineEventItem } from './machines';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const CELL_WIDTH = 150;
const REVIEW_WIDTH = 320;
/** The word of the filter in the address. */
const OPEN = 'open';

type Row = MachineEventItem & Record<string, unknown>;

/** Whether a person has to look at a message, why, and what somebody found out. */
function Review({ event, time, onReview }: { event: MachineEventItem; time: (instant: string) => string; onReview: (() => void) | null }) {
  const { t } = useTranslation();
  const { review, reviewedAt, reviewedByName, reviewNote } = event;
  if (review === null) {
    return <Text color="secondary">{t('machines.clear')}</Text>;
  }

  if (reviewedAt !== null) {
    return (
      <VStack gap={1}>
        <Text>{t(`machines.reviews.${review}`)}</Text>
        <Text>{reviewNote}</Text>
        <Text type="supporting" color="secondary">
          {t('machines.reviewedBy', { name: reviewedByName ?? t('reliability.formerMember'), time: time(reviewedAt) })}
        </Text>
      </VStack>
    );
  }

  return (
    <VStack gap={1}>
      <HStack><Badge variant="warning" label={t('machines.needsReview')} /></HStack>
      <Text>{t(`machines.reviews.${review}`)}</Text>
      <Text>{t(`machines.next.${review}`)}</Text>
      {onReview && (
        <HStack>
          <Button label={`${t('machines.markReviewed')}: ${event.code}, ${time(event.occurredAt)}`} onClick={onReview}>
            {t('machines.markReviewed')}
          </Button>
        </HStack>
      )}
    </VStack>
  );
}

/** What the machines said, and which messages a person has to look at. */
export default function MachineEventsPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const { timeZone, dateTimeIn } = useDates();
  const address = useAddressFilter();
  const isOpenOnly = address.text('review') === OPEN;
  const { data, error } = useMachineEvents({ facilityId: address.id('site'), needsReview: isOpenOnly, page: address.page });
  const { data: tree, error: treeError } = useLocationTree();
  const [open, setOpen] = useState<MachineEventItem | null>(null);
  // A message that somebody checked has no button any more, and in the filtered list no row.
  useFocusAfter(open !== null);
  const timeAt = (facilityId: string) => (instant: string) => (
    dateTimeIn(tree?.find(({ id }) => id === facilityId)?.timeZone ?? timeZone, instant)
  );
  return (
    <Page title={t('nav.machineEvents')}>
      {tree && <Text>{t('machines.siteTimes')}</Text>}
      {!tree && treeError && <Text>{t('workOrders.dueHelp', { zone: timeZone })}</Text>}
      <ListFrame
        address={address}
        filters={(
          <>
            <SiteFilter address={address} rights={['ViewAssets']} />
            <Selector
              label={t('machines.review')}
              value={isOpenOnly ? OPEN : null}
              placeholder={t('machines.anyReview')}
              options={[{ value: OPEN, label: t('machines.needsReview') }]}
              onChange={(value) => address.change('review', value)}
              hasClear
            />
          </>
        )}
        none={t('machines.noEvents')}
        error={error ?? treeError}
        // A time in the wrong time zone would only be right a moment later.
        data={tree || treeError ? data : undefined}
      >
        <RecordTable<Row>
          aria-label={t('nav.machineEvents')}
          idKey="id"
          data={data?.items ?? []}
          columns={[
            {
              key: 'code', header: t('machines.message'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ code, meaning }) => (
                <VStack gap={0}>
                  <Text>{code}</Text>
                  <Text type="supporting" color="secondary">{meaning ?? t('machines.noMeaning')}</Text>
                </VStack>
              ),
            },
            {
              key: 'asset', header: t('requests.asset'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ asset, device, sourceSystem }) => (
                <VStack gap={0}>
                  <Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link>
                  <Text type="supporting" color="secondary">{`${device}, ${sourceSystem}`}</Text>
                </VStack>
              ),
            },
            {
              key: 'state', header: t('locations.state'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ state, kind }) => (
                <VStack gap={0}>
                  <Text>{t(`machines.states.${state}`)}</Text>
                  <Text type="supporting" color="secondary">{t(`machines.kinds.${kind}`)}</Text>
                </VStack>
              ),
            },
            {
              key: 'occurredAt', header: t('machines.occurredAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ occurredAt, facilityId }) => <Text>{timeAt(facilityId)(occurredAt)}</Text>,
            },
            {
              key: 'receivedAt', header: t('machines.receivedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ receivedAt, facilityId }) => <Text>{timeAt(facilityId)(receivedAt)}</Text>,
            },
            {
              key: 'review', header: t('machines.review'), width: proportional(2, { minWidth: REVIEW_WIDTH }),
              renderCell: (item) => (
                <Review
                  event={item}
                  time={timeAt(item.facilityId)}
                  onReview={isAllowedIn(account, 'ManageWorkOrders', item.facilityId) ? () => setOpen(item) : null}
                />
              ),
            },
          ]}
        />
      </ListFrame>
      {open && <ReviewDialog event={open} onClose={() => setOpen(null)} />}
    </Page>
  );
}
