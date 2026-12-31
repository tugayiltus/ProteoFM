import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { assetAddress } from '../assets/assets';
import { useAmounts } from '../meters/useAmounts';
import { SiteFilter } from '../reports/SiteFilter';
import { DaysOf } from './DaysOf';
import { useEnergy, type EnergyReport } from './channels';
import { useSpans } from './spans';
import { useDaysOf } from './useDaysOf';

const NAME_WIDTH = 200;
const CELL_WIDTH = 150;

type Site = EnergyReport['facilities'][number] & Record<string, unknown>;
type Asset = EnergyReport['assets'][number] & { id: string; site: string } & Record<string, unknown>;
type Amount = Pick<Site, 'use' | 'useInGaps' | 'gapSeconds' | 'isComplete'>;

/** The columns that both tables share: the use, the use inside gaps apart from it, and whether values are missing. */
function useEnergyColumns(unit: string) {
  const { t } = useTranslation();
  const amount = useAmounts();
  const span = useSpans();
  return [
    {
      key: 'use', header: t('series.use'), width: proportional(1, { minWidth: CELL_WIDTH }),
      renderCell: ({ use }: Amount) => <Text>{use === null ? t('series.noValue') : amount(use, unit)}</Text>,
    },
    {
      key: 'useInGaps', header: t('energy.inGaps'), width: proportional(1, { minWidth: CELL_WIDTH }),
      renderCell: ({ useInGaps }: Amount) => <Text>{useInGaps > 0 ? amount(useInGaps, unit) : t('energy.nothing')}</Text>,
    },
    {
      key: 'isComplete', header: t('energy.values'), width: proportional(1, { minWidth: CELL_WIDTH }),
      renderCell: ({ isComplete, gapSeconds }: Amount) => (
        <VStack gap={0}>
          <Text>{t(isComplete ? 'energy.complete' : 'energy.incomplete')}</Text>
          {gapSeconds > 0 && <Text type="supporting" color="secondary">{t('series.gap', { time: span(gapSeconds) })}</Text>}
        </VStack>
      ),
    },
  ];
}

function Report({ report: { unit, facilities, assets } }: { report: EnergyReport }) {
  const { t } = useTranslation();
  const columns = useEnergyColumns(unit);
  const sites = new Map(facilities.map(({ id, name }) => [id, name]));
  const rows = assets.map((one): Asset => ({ ...one, id: `${one.asset.id} ${one.isSubmeter}`, site: sites.get(one.facilityId) ?? '' }));
  if (facilities.length === 0 && assets.length === 0) {
    return <Text>{t('energy.none')}</Text>;
  }

  return (
    <VStack gap={6}>
      <VStack gap={3}>
        <Heading level={2}>{t('energy.sites')}</Heading>
        <Text>{t('energy.sitesHelp')}</Text>
        <Table<Site>
          aria-label={t('energy.sites')}
          idKey="id"
          data={facilities}
          columns={[
            {
              key: 'name', header: t('members.site'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ name }) => <Text>{name}</Text>,
            },
            ...columns,
          ]}
        />
      </VStack>
      <VStack gap={3}>
        <Heading level={2}>{t('energy.assets')}</Heading>
        {rows.length === 0 && <Text>{t('energy.noAssets')}</Text>}
        {rows.length > 0 && (
          <Table<Asset>
            aria-label={t('energy.assets')}
            idKey="id"
            data={rows}
            columns={[
              {
                key: 'asset', header: t('requests.asset'), width: proportional(2, { minWidth: NAME_WIDTH }),
                renderCell: ({ asset, isSubmeter, site }) => (
                  <VStack gap={0}>
                    <Link href={assetAddress(asset.id)}>{sampleName(t, asset)}</Link>
                    <Text type="supporting" color="secondary">{site}</Text>
                    {isSubmeter && <Text type="supporting" color="secondary">{t('energy.submeter')}</Text>}
                  </VStack>
                ),
              },
              ...columns,
            ]}
          />
        )}
      </VStack>
    </VStack>
  );
}

/** The energy that sites and assets have used in a period. */
export default function EnergyPage() {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const days = useDaysOf(address);
  const { data, error } = useEnergy({ from: days.from, to: days.to, site: address.id('site') });
  return (
    <Page title={t('nav.energy')}>
      <HStack gap={3} wrap="wrap">
        <SiteFilter address={address} rights={['ViewAssets']} />
        <DaysOf days={days} />
      </HStack>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && !error && <Report report={data} />}
    </Page>
  );
}
