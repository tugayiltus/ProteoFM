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
import type { LocationItem } from '../locations/locations';
import { typeName } from '../workCatalog/workCatalog';
import { ReadingPlanFields } from './ReadingPlanFields';
import { METER_KINDS, type MeterDetails, type MeterTerms } from './meters';
import { useMeterFields } from './useMeterFields';

const FIRST_INTERVAL = '30';

export interface MeterEntry { assetId: string; unit: string; kind: (typeof METER_KINDS)[number]; isActive: boolean; terms: MeterTerms }

interface Props {
  tree: LocationItem[];
  /** The meter that is being changed. It keeps its asset, its unit and its kind. */
  edited?: MeterDetails;
  /** The asset that a new meter starts with. */
  asset?: { id: string; code: string; name: string; facilityId: string; isSample: boolean } | null;
  onSave: (entry: MeterEntry) => Promise<unknown>;
  /** Starts again from the current state after another person has changed it. */
  onReload?: () => Promise<unknown>;
}

/** What a meter counts, how often it is read, and which work asks for a reading that is late. */
export function MeterForm({ tree, edited, asset: firstAsset = null, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const fields = useMeterFields();
  const meter = edited?.meter;
  const start = meter?.asset ?? firstAsset;
  const [asset, setAsset] = useState<Entry | null>(start && assetEntry(t, start));
  const [type, setType] = useState<Entry | null>(edited ? { id: edited.readingWorkType.id, label: typeName(t, edited.readingWorkType) } : null);
  const [team, setTeam] = useState<Entry | null>(edited ? { id: edited.readingTeam.id, label: edited.readingTeam.name } : null);
  const [isActive, setIsActive] = useState(meter?.isActive ?? true);
  const [reset, setReset] = useState<string[]>([]);
  const nextReading = meter ? clockTime(meter.nextReadingAt, fields.timeZone) : fields.now;
  const form = useForm({
    initial: {
      facilityId: meter?.facilityId ?? firstAsset?.facilityId ?? '',
      assetId: start?.id ?? '',
      name: meter?.name ?? '',
      unit: meter?.unit ?? '',
      kind: meter?.kind ?? 'Counter',
      intervalDays: edited?.intervalDays.toString() ?? FIRST_INTERVAL,
      nextReadingAt: nextReading,
      readingTitle: edited?.readingTitle ?? '',
      readingWorkTypeId: edited?.readingWorkType.id ?? '',
      readingTeamId: edited?.readingTeam.id ?? '',
    },
    required: [
      'facilityId', 'assetId', 'name', 'unit', 'kind', 'intervalDays', 'nextReadingAt', 'readingTitle', 'readingWorkTypeId', 'readingTeamId',
    ],
    submit: async (values) => {
      fields.check(['intervalDays', 'nextReadingAt']);
      await onSave({
        assetId: values.assetId,
        unit: values.unit.trim(),
        kind: oneOf(METER_KINDS, values.kind) ?? 'Counter',
        isActive,
        terms: {
          name: values.name.trim(),
          intervalDays: Number(values.intervalDays),
          // The clock shows no seconds, so a time that nobody changed goes back as it came.
          nextReadingAt: meter && values.nextReadingAt === nextReading
            ? meter.nextReadingAt
            : fields.instantFrom('nextReadingAt', values.nextReadingAt),
          readingTitle: values.readingTitle.trim(),
          readingWorkTypeId: values.readingWorkTypeId,
          readingTeamId: values.readingTeamId,
        },
      });
    },
  });
  const { facilityId: site, unit } = form.values;
  const sites = tree.filter((item) => item.kind === 'Facility' && item.isActive && isAllowedIn(account, 'ManageWorkOrders', item.id));
  // Asset and team belong to the site.
  const changeSite = (value: string) => {
    setReset([...(asset ? [t('requests.asset')] : []), ...(team ? [t('approvals.team')] : [])]);
    form.set('facilityId', value);
    form.set('assetId', '');
    form.set('readingTeamId', '');
    setAsset(null);
    setTeam(null);
  };
  return (
    <>
      <UnsavedChanges isUnsaved={(form.isUnsaved || isActive !== (meter?.isActive ?? true)) && !form.isPending} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('requests.where')} help={t(edited ? 'meters.assetStays' : 'meters.whereHelp')}>
            {edited && <Text>{asset?.label}</Text>}
            {!edited && (
              <Selector
                {...form.field('facilityId')}
                label={t('members.site')}
                placeholder={t('common.choose')}
                options={sites.map((item) => namedOption(t, item))}
                onChange={changeSite}
                description={reset.length > 0 ? t('assets.resetWithSite', { fields: reset.join(', ') }) : undefined}
                hasSearch
              />
            )}
            {!edited && site && (
              <AssetPicker
                label={t('requests.asset')}
                placeholder={t('common.choose')}
                site={site}
                value={asset}
                onChange={(next) => {
                  setAsset(next);
                  form.set('assetId', next?.id ?? '');
                }}
                status={form.field('assetId').status}
              />
            )}
          </SettingsGroup>
          <SettingsGroup title={t('meters.meter')} help={t('meters.meterHelp')}>
            <TextInput {...form.field('name')} label={t('locations.name')} />
            {edited && <Text>{`${t(`meters.kind.${edited.meter.kind}`)}, ${unit}`}</Text>}
            {!edited && (
              <>
                <Selector
                  {...form.field('kind')}
                  label={t('locations.kind')}
                  options={METER_KINDS.map((value) => ({ value, label: t(`meters.kind.${value}`) }))}
                />
                <TextInput {...form.field('unit')} label={t('meters.unit')} description={t('meters.unitHelp')} />
              </>
            )}
            {edited && <CheckboxInput label={t('meters.inUse')} value={isActive} onChange={setIsActive} />}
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
