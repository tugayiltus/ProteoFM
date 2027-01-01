import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { namedOption } from '../../shell/samples';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { clockTime } from '../../shell/zonedTime';
import { AssetPicker } from '../assets/RecordPicker';
import { assetEntry, oneOf, type Entry } from '../assets/assets';
import { placesIn, type LocationItem } from '../locations/locations';
import { NumberField } from '../meters/MeterInputs';
import { ReadingPlanFields } from '../meters/ReadingPlanFields';
import { useMeterFields } from '../meters/useMeterFields';
import { typeName } from '../workCatalog/workCatalog';
import type { MeasurementDetails, MeasurementTerms } from './measurements';

const FIRST_INTERVAL = '30';
const FIRST_DECIMALS = '1';
const TARGETS = ['asset', 'location'] as const;

export interface MeasurementEntry {
  assetId: string | null; locationId: string | null; kind: string; unit: string; isActive: boolean; terms: MeasurementTerms;
}

interface Props {
  tree: LocationItem[];
  /** The measurement that is being changed. It keeps its place, its kind and its unit. */
  edited?: MeasurementDetails;
  /** The asset or the location that a new measurement starts with. */
  asset?: { id: string; code: string; name: string; facilityId: string; isSample: boolean } | null;
  location?: LocationItem | null;
  onSave: (entry: MeasurementEntry) => Promise<unknown>;
  /** Starts again from the current state after another person has changed it. */
  onReload?: () => Promise<unknown>;
}

/** What is measured and where, how often it is read, and with which device. */
export function MeasurementForm({ tree, edited, asset: firstAsset = null, location: firstLocation = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const fields = useMeterFields();
  const item = edited?.measurement;
  const [asset, setAsset] = useState<Entry | null>(firstAsset && assetEntry(t, firstAsset));
  const [device, setDevice] = useState<Entry | null>(edited?.device ? assetEntry(t, edited.device) : null);
  const [type, setType] = useState<Entry | null>(edited ? { id: edited.readingWorkType.id, label: typeName(t, edited.readingWorkType) } : null);
  const [team, setTeam] = useState<Entry | null>(item ? { id: item.team.id, label: item.team.name } : null);
  const [isActive, setIsActive] = useState(item?.isActive ?? true);
  const [isReviewed, setIsReviewed] = useState(edited?.reviewsInvalidDevice ?? true);
  const [reset, setReset] = useState<string[]>([]);
  const nextReading = item ? clockTime(item.nextReadingAt, fields.timeZone) : fields.now;
  const form = useForm({
    initial: {
      facilityId: item?.facilityId ?? firstAsset?.facilityId ?? firstLocation?.facilityId ?? '',
      target: firstLocation ? 'location' : 'asset',
      assetId: firstAsset?.id ?? '',
      locationId: firstLocation?.id ?? '',
      name: item?.name ?? '',
      kind: item?.kind ?? '',
      unit: item?.unit ?? '',
      decimals: item?.decimals.toString() ?? FIRST_DECIMALS,
      deviceId: edited?.device?.id ?? '',
      intervalDays: edited?.intervalDays.toString() ?? FIRST_INTERVAL,
      nextReadingAt: nextReading,
      readingTitle: edited?.readingTitle ?? '',
      readingWorkTypeId: edited?.readingWorkType.id ?? '',
      readingTeamId: item?.team.id ?? '',
    },
    required: ({ target }) => [
      'facilityId', 'name', 'kind', 'unit', 'decimals', 'intervalDays', 'nextReadingAt', 'readingTitle', 'readingWorkTypeId', 'readingTeamId',
      ...(edited ? [] : [target === 'location' ? 'locationId' as const : 'assetId' as const]),
    ],
    submit: async (values) => {
      fields.check(['decimals', 'intervalDays', 'nextReadingAt']);
      const isLocation = values.target === 'location';
      await onSave({
        assetId: isLocation ? null : values.assetId,
        locationId: isLocation ? values.locationId : null,
        kind: values.kind.trim(),
        unit: values.unit.trim(),
        isActive,
        terms: {
          reading: {
            name: values.name.trim(),
            intervalDays: Number(values.intervalDays),
            // The clock shows no seconds, so a time that nobody changed goes back as it came.
            nextReadingAt: item && values.nextReadingAt === nextReading
              ? item.nextReadingAt
              : fields.instantFrom('nextReadingAt', values.nextReadingAt),
            readingTitle: values.readingTitle.trim(),
            readingWorkTypeId: values.readingWorkTypeId,
            readingTeamId: values.readingTeamId,
          },
          decimals: Number(values.decimals),
          deviceId: values.deviceId || null,
          reviewsInvalidDevice: isReviewed,
        },
      });
    },
  });
  const { facilityId: site, target } = form.values;
  const sites = tree.filter((one) => one.kind === 'Facility' && one.isActive && isAllowedIn(account, 'ManageWorkOrders', one.id));
  const chooseAsset = (next: Entry | null) => {
    setAsset(next);
    form.set('assetId', next?.id ?? '');
  };
  const chooseDevice = (next: Entry | null) => {
    setDevice(next);
    form.set('deviceId', next?.id ?? '');
  };
  // The place, the device and the team belong to the site.
  const changeSite = (value: string) => {
    setReset([
      ...(asset ? [t('requests.asset')] : []),
      ...(form.values.locationId ? [t('requests.place')] : []),
      ...(device ? [t('measurements.device')] : []),
      ...(team ? [t('approvals.team')] : []),
    ]);
    form.set('facilityId', value);
    form.set('locationId', '');
    form.set('readingTeamId', '');
    setTeam(null);
    chooseAsset(null);
    chooseDevice(null);
  };
  const isUnsaved = form.isUnsaved || isActive !== (item?.isActive ?? true) || isReviewed !== (edited?.reviewsInvalidDevice ?? true);
  return (
    <>
      <UnsavedChanges isUnsaved={isUnsaved && !form.isPending} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('requests.where')} help={t(edited ? 'measurements.placeStays' : 'measurements.whereHelp')}>
            {item && <Text>{(item.asset ?? item.location)?.name}</Text>}
            {!edited && (
              <Selector
                {...form.field('facilityId')}
                label={t('members.site')}
                placeholder={t('common.choose')}
                options={sites.map((one) => namedOption(t, one))}
                onChange={changeSite}
                description={reset.length > 0 ? t('assets.resetWithSite', { fields: reset.join(', ') }) : undefined}
                hasSearch
              />
            )}
            {!edited && (
              <Selector
                {...form.field('target')}
                label={t('measurements.target')}
                options={TARGETS.map((value) => ({ value, label: t(`measurements.targets.${value}`) }))}
                onChange={(value) => form.set('target', oneOf(TARGETS, value) ?? 'asset')}
              />
            )}
            {!edited && site && target === 'asset' && (
              <AssetPicker
                label={t('requests.asset')}
                placeholder={t('common.choose')}
                site={site}
                value={asset}
                onChange={chooseAsset}
                status={form.field('assetId').status}
              />
            )}
            {!edited && site && target === 'location' && (
              <Selector
                {...form.field('locationId')}
                label={t('requests.place')}
                placeholder={t('common.choose')}
                options={placesIn(t, tree, site, null)}
                hasSearch
              />
            )}
          </SettingsGroup>
          <SettingsGroup title={t('measurements.measurement')} help={t('measurements.measurementHelp')}>
            <TextInput {...form.field('name')} label={t('locations.name')} />
            {item && <Text>{`${item.kind}, ${item.unit}`}</Text>}
            {!edited && (
              <>
                <TextInput {...form.field('kind')} label={t('measurements.kind')} description={t('measurements.kindHelp')} />
                <TextInput {...form.field('unit')} label={t('meters.unit')} description={t('measurements.unitHelp')} />
              </>
            )}
            <NumberField
              name="decimals"
              label={t('measurements.decimals')}
              description={t('measurements.decimalsHelp')}
              field={form.field('decimals')}
              fields={fields}
              isInteger
            />
            {edited && <CheckboxInput label={t('measurements.inUse')} value={isActive} onChange={setIsActive} />}
          </SettingsGroup>
          <SettingsGroup title={t('measurements.device')} help={t('measurements.deviceHelp')}>
            {site && (
              <AssetPicker
                label={t('measurements.device')}
                placeholder={t('measurements.anyDevice')}
                site={site}
                value={device}
                onChange={chooseDevice}
                status={form.field('deviceId').status}
              />
            )}
            <CheckboxInput label={t('measurements.reviewsDevice')} value={isReviewed} onChange={setIsReviewed} />
          </SettingsGroup>
          <ReadingPlanFields
            site={site}
            form={form}
            fields={fields}
            type={type}
            onType={setType}
            team={team}
            onTeam={setTeam}
          />
          <ProblemBanner
            error={form.error}
            endContent={onReload && isConflict(form.error)
              ? <ConfirmButton label={t('common.reload')} question={t('unsaved.text')} onConfirm={onReload} />
              : undefined}
          />
          <Unconfirmed error={form.error} />
          <HStack gap={2}>
            <Button type="submit" variant="primary" label={t('common.save')} isLoading={form.isPending} />
          </HStack>
        </VStack>
      </form>
    </>
  );
}
