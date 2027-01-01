import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { RecordTable } from '../../shell/RecordTable';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { Waiting } from '../assets/Waiting';
import { useAsset, type AssetDetails } from '../assets/assets';
import { HistoryPart } from '../measurements/HistoryPart';
import { healthAddress } from './health';
import { newPilotAddress, pilotAddress, usePilots, type Pilot } from './pilots';

const CELL_WIDTH = 150;

function Runs({ assetId }: { assetId: string }) {
  const { t } = useTranslation();
  const { day, dateTime } = useDates();
  const address = useAddressFilter();
  const { data, error } = usePilots(assetId, address.page);
  return (
    <HistoryPart
      title={t('pilots.list')}
      none={t('pilots.none')}
      data={data}
      error={error}
      page={address.page}
      onPage={(page) => address.change('page', page.toString())}
    >
      <RecordTable<Pilot & Record<string, unknown>>
        aria-label={t('pilots.list')}
        idKey="id"
        data={data?.items ?? []}
        columns={[
          {
            key: 'channel', header: t('pilots.sensor'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ id, channel }) => <Link href={pilotAddress(assetId, id)}>{channel.name}</Link>,
          },
          {
            key: 'from', header: t('pilots.days'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ from, to }) => <Text>{t('period.span', { from: day(from), to: day(to) })}</Text>,
          },
          {
            key: 'result', header: t('pilots.outcome'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ result }) => <Text>{t(result.shortages.length > 0 ? 'pilots.tooLittle' : 'pilots.hasResult')}</Text>,
          },
          {
            key: 'createdAt', header: t('pilots.startedAt'), width: proportional(1, { minWidth: CELL_WIDTH }),
            renderCell: ({ createdAt, createdBy }) => (
              <VStack gap={0}>
                <Text>{dateTime(createdAt)}</Text>
                <Text type="supporting" color="secondary">{createdBy ?? t('workPage.formerMember')}</Text>
              </VStack>
            ),
          },
        ]}
      />
    </HistoryPart>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const canRun = isAllowedIn(useSignedIn(), 'ManageWorkOrders', asset.facilityId);
  return (
    <Page
      title={t('pilots.titleOf', { asset: sampleName(t, asset) })}
      actions={(
        <>
          {canRun && !asset.isSample && <Button variant="primary" label={t('pilots.new')} href={newPilotAddress(asset.id)} />}
          <Link href={healthAddress(asset.id)}>{t('pilots.toHealth')}</Link>
        </>
      )}
    >
      <Text color="secondary">{t('pilots.help')}</Text>
      <Text>{t('pilots.limits')}</Text>
      {asset.isSample && <Banner status="info" container="card" title={t('pilots.sample')} />}
      {!canRun && <Banner status="info" container="card" title={t('pilots.noRight')} />}
      {canRun && <Runs assetId={asset.id} />}
    </Page>
  );
}

/** The pilot runs of one asset. Each looks back at the values of one sensor and changes nothing. */
export default function PilotsPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}
