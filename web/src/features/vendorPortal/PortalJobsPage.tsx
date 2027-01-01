import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { JOB_COLORS } from '../vendors/vendors';
import { isGone, portalJobAddress, usePortalJobs } from './portal';

/** The jobs that the organization gave to this outside person, and nothing else. */
export default function PortalJobsPage() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  const { data, error } = usePortalJobs(page);
  const jobs = isGone(error) ? undefined : data;
  return (
    <Page title={t('portal.title')}>
      <ProblemBanner error={isGone(error) ? null : error} />
      {isGone(error) && <EmptyState title={t('portal.noAccess')} description={t('portal.noAccessHelp')} headingLevel={2} />}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {jobs?.total === 0 && <EmptyState title={t('portal.none')} description={t('portal.noneHelp')} headingLevel={2} />}
      {jobs && jobs.items.length > 0 && (
        <List hasDividers aria-label={t('portal.title')}>
          {jobs.items.map(({ id, number, title, status, place, serviceDueAt }) => (
            <ListItem
              key={id}
              label={<Link href={portalJobAddress(id)}>{title}</Link>}
              description={(
                <VStack gap={1}>
                  <HStack gap={2} wrap="wrap">
                    <Badge variant={JOB_COLORS[status]} label={t(`vendorJobs.statuses.${status}`)} />
                    <Text>{number}</Text>
                  </HStack>
                  <Text>{place.join(' › ')}</Text>
                  {serviceDueAt && <Text>{`${t('vendorJobs.serviceDue')}: ${dateTime(serviceDueAt)}`}</Text>}
                </VStack>
              )}
            />
          ))}
        </List>
      )}
      {jobs && jobs.total > PAGE_SIZE && (
        <Pagination page={page} onChange={(next) => change('page', String(next))} totalItems={jobs.total} pageSize={PAGE_SIZE} />
      )}
    </Page>
  );
}
