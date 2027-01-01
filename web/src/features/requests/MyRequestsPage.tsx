import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { placeName } from '../assets/assets';
import { newRequestAddress, requestAddress, STATUS_COLORS, useMyRequests, type PortalRequestItem } from './requests';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TITLE_WIDTH = 200;
const CELL_WIDTH = 140;
/** As wide as the longest text of a badge. */
const STATE_WIDTH = 170;

/** The way of a request that is not rejected or cancelled. */
const STEPS: PortalRequestItem['status'][] = ['Waiting', 'Accepted', 'InProgress', 'Done'];

/** What the signed-in person asked for, the newest first. */
export default function MyRequestsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  const { data, error } = useMyRequests(page);
  const add = <Button label={t('requests.new')} variant="primary" href={newRequestAddress()} />;
  return (
    <Page title={t('requests.title')} actions={add}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <EmptyState title={t('requests.none')} actions={add} />}
      {data && data.items.length > 0 && (
        <RecordTable<PortalRequestItem & Record<string, unknown>>
          aria-label={t('requests.title')}
          idKey="id"
          data={data.items}
          columns={[
            {
              key: 'title', header: t('requests.subject'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ id, title, number }) => (
                <VStack gap={0}>
                  <Link href={requestAddress(id)}>{title}</Link>
                  <Text type="supporting" color="secondary">{number}</Text>
                </VStack>
              ),
            },
            {
              key: 'status', header: t('requests.status'), width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: ({ status }) => (
                <VStack gap={1}>
                  <HStack><Badge variant={STATUS_COLORS[status]} label={t(`requests.${status}`)} /></HStack>
                  {STEPS.includes(status) && (
                    <Text type="supporting" color="secondary">{t('requests.step', { step: STEPS.indexOf(status) + 1, steps: STEPS.length })}</Text>
                  )}
                </VStack>
              ),
            },
            {
              key: 'place', header: t('requests.place'), width: proportional(2, { minWidth: TITLE_WIDTH }),
              renderCell: ({ place }) => <Text>{placeName(place)}</Text>,
            },
            {
              key: 'createdAt', header: t('requests.sentAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ createdAt }) => <Text>{dateTime(createdAt)}</Text>,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </Page>
  );
}
