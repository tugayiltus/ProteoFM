import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { PeriodFilter } from '../reports/PeriodFilter';
import { SiteFilter } from '../reports/SiteFilter';
import { periodOf } from '../reports/period';
import { useAmounts } from '../reports/useAmounts';
import { downtimeAddress, useCriticalReliability, type CriticalAssetReliability } from './reliability';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const CELL_WIDTH = 140;
const REPORT_RIGHTS = ['ViewReports'] as const;

type Row = CriticalAssetReliability & Record<string, unknown>;

/** The figures of the critical assets side by side. */
export default function CriticalReliabilityPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const period = periodOf(address.text);
  const { data, error } = useCriticalReliability({ site: address.id('site'), period, page: address.page });
  const { count, hours, percent } = useAmounts();
  const known = (value: number | null, write: (amount: number) => string) => (value === null ? t('reliability.unknown') : write(value));
  const column = (key: string, header: string, write: (figures: CriticalAssetReliability['figures']) => string) => ({
    key, header, width: proportional(1, { minWidth: CELL_WIDTH }), renderCell: ({ figures }: Row) => write(figures),
  });
  return (
    <Page title={t('reliability.criticalTitle')} actions={<Link href="/assets/critical">{t('dashboard.allCritical')}</Link>}>
      <Text color="secondary">{t('reliability.criticalHelp')}</Text>
      <ListFrame
        address={address}
        filters={(
          <>
            <PeriodFilter address={address} period={period} />
            <SiteFilter address={address} rights={REPORT_RIGHTS} />
          </>
        )}
        none={t('dashboard.noCritical')}
        error={error}
        data={data}
      >
        <RecordTable<Row>
          aria-label={t('reliability.criticalTitle')}
          data={(data?.items ?? []).map((item) => ({ ...item, id: item.asset.id }))}
          idKey="id"
          columns={[
            {
              key: 'asset', header: t('assets.asset'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ asset }) => (
                <VStack gap={0}>
                  <Link href={downtimeAddress(asset.id)}>{sampleName(t, asset)}</Link>
                  <Text type="supporting" color="secondary">{asset.code}</Text>
                </VStack>
              ),
            },
            column('standing', t('reliability.standing'), ({ standingHours }) => known(standingHours, hours)),
            column('unplanned', t('reliability.unplanned'), ({ unplannedHours }) => known(unplannedHours, hours)),
            column('failures', t('reliability.failures'), ({ failures }) => known(failures, count)),
            column('mtbf', t('reliability.mtbf'), ({ hoursBetweenFailures }) => known(hoursBetweenFailures, hours)),
            column('maintenance', t('reliability.maintenance'), ({ maintenance: { done, due, share } }) => known(share, () => percent(done, due))),
          ]}
        />
      </ListFrame>
    </Page>
  );
}
