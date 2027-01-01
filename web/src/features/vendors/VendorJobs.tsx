import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import type { components } from '../../api/schema';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { JOB_COLORS, useJobsOfVendor } from './vendors';

const NAME_WIDTH = 185;
const TEXT_WIDTH = 150;
const STATE_WIDTH = 185;

type Row = components['schemas']['VendorJobSummary'] & Record<string, unknown>;

/** The jobs of the vendor, the newest first. */
export function VendorJobs({ id }: { id: string }) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  const { data, error } = useJobsOfVendor(id, page);
  const column = (key: string, header: string, text: (job: Row) => string) => ({
    key, header, width: proportional(1, { minWidth: TEXT_WIDTH }), renderCell: (job: Row) => <Text>{text(job)}</Text>,
  });
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.total === 0 && <EmptyState title={t('vendors.noJobs')} headingLevel={2} />}
      {data && data.items.length > 0 && (
        <RecordTable<Row>
          aria-label={t('vendors.tabs.jobs')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'number',
              header: t('vendorJobs.work'),
              width: proportional(2, { minWidth: NAME_WIDTH }),
              // Without the right to see the work only its number stands here.
              renderCell: ({ workOrderId, number, title }) => (
                workOrderId ? <Link href={`/work-orders/${workOrderId}`}>{`${number} · ${title ?? ''}`}</Link> : <Text>{number}</Text>
              ),
            },
            {
              key: 'status',
              header: t('locations.state'),
              width: proportional(1, { minWidth: STATE_WIDTH }),
              renderCell: ({ status }) => <Badge variant={JOB_COLORS[status]} label={t(`vendorJobs.statuses.${status}`)} />,
            },
            column('facilityName', t('members.site'), ({ facilityName }) => facilityName),
            column('dispatchedAt', t('vendorJobs.dispatchedAt'), ({ dispatchedAt }) => dateTime(dispatchedAt)),
            column('serviceDueAt', t('vendorJobs.serviceDue'), ({ serviceDueAt }) => (serviceDueAt ? dateTime(serviceDueAt) : '–')),
            column('closedAt', t('vendorJobs.closedAt'), ({ closedAt }) => (closedAt ? dateTime(closedAt) : '–')),
            column('score', t('vendors.rating'), ({ score }) => score?.toString() ?? '–'),
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination label={t('checks.pages', { list: t('vendors.tabs.jobs') })} page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}
