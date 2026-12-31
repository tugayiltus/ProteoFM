import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { api, ApiError, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { sampleName } from '../../shell/samples';
import { useCreateOnce } from '../../shell/useCreateOnce';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { DayInput } from '../assets/DayInput';
import { Waiting } from '../assets/Waiting';
import { useAsset, useOrgId, type AssetDetails } from '../assets/assets';
import type { ChannelItem } from '../channels/channels';
import { useMeterFields } from '../meters/useMeterFields';
import { pilotAddress, pilotsAddress, useSensors } from './pilots';
import { useSendReliability } from './reliability';

const EXISTS = 'condition_pilot.exists';
const NO_SIGNAL = 'condition_pilot.no_signal';

/** The server refuses the whole run when its channel has no sensor. The person corrects that at the field, so the reason stands there. */
const atSensor = (error: unknown) => (
  error instanceof ApiError && error.code === NO_SIGNAL ? new ApiError(error.status, error.code, { channelId: ['no_signal'] }) : error
);

function PilotForm({ assetId, sensors }: { assetId: string; sensors: readonly ChannelItem[] }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const navigate = useNavigate();
  const fields = useMeterFields();
  const { refresh } = useSendReliability();
  const { create } = useCreateOnce();
  const form = useForm({
    initial: { channelId: '', from: '', to: '' },
    required: ['channelId', 'from', 'to'],
    submit: async (body) => {
      fields.check(['from', 'to']);
      const id = await create((headers) => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{assetId}/condition-pilots', {
        params: { path: { orgId, assetId } }, headers, body,
      }))).catch((error: unknown) => {
        // The run that is there already can be the one of somebody else, so the list is read again.
        void refresh();
        throw atSensor(error);
      });
      await refresh();
      // A second try after a lost answer is only confirmed, without the run. The list shows it then.
      await navigate(id ? pilotAddress(assetId, id) : pilotsAddress(assetId), { replace: true });
    },
  });
  const isThere = form.error instanceof ApiError && form.error.code === EXISTS;
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved && !isThere} />
      <ProblemBanner
        error={form.error}
        endContent={isThere ? <Link href={pilotsAddress(assetId)}>{t('pilots.see')}</Link> : undefined}
        texts={{ [EXISTS]: t('pilots.exists') }}
      />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('pilots.sensor')} help={t('pilots.sensorHelp')}>
            <Selector
              {...form.field('channelId')}
              label={t('pilots.sensor')}
              placeholder={t('common.choose')}
              options={sensors.map(({ id, name, meter, isActive }) => ({
                value: id, label: [name, meter.name, ...(isActive ? [] : [t('channels.outOfUse')])].join(', '),
              }))}
              hasSearch
            />
          </SettingsGroup>
          <SettingsGroup title={t('pilots.days')} help={t('pilots.daysHelp')}>
            <DayInput label={t('period.from')} input={form.field('from')} onEntryErrorChange={fields.watch('from')} />
            <DayInput label={t('period.to')} input={form.field('to')} onEntryErrorChange={fields.watch('to')} />
          </SettingsGroup>
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('pilots.start')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}

function NewRun({ assetId }: { assetId: string }) {
  const { t } = useTranslation();
  const { data, error } = useSensors(assetId);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <Banner status="info" container="card" title={t('pilots.noSensor')} />}
      {data && data.length > 0 && <PilotForm assetId={assetId} sensors={data} />}
    </>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const canRun = isAllowedIn(useSignedIn(), 'ManageWorkOrders', asset.facilityId);
  return (
    <Page title={t('pilots.new')} actions={<Link href={pilotsAddress(asset.id)}>{t('pilots.of')}</Link>}>
      <Text>{sampleName(t, asset)}</Text>
      <Text>{t('pilots.limits')}</Text>
      {asset.isSample && <Banner status="info" container="card" title={t('pilots.sample')} />}
      {!canRun && <Banner status="info" container="card" title={t('pilots.noRight')} />}
      {canRun && !asset.isSample && <NewRun assetId={asset.id} />}
    </Page>
  );
}

/** Starts a pilot run with one sensor and the days that it looks back at. */
export default function NewPilotPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}
