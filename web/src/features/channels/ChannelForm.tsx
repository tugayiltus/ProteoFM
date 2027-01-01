import { Button } from '@astryxdesign/core/Button';
import { CheckboxInput } from '@astryxdesign/core/CheckboxInput';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useDates } from '../../shell/useDates';
import { useForm, type Form } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { LARGEST_ANSWER, RecordPicker } from '../assets/RecordPicker';
import { oneOf, useOrgId, type Entry } from '../assets/assets';
import { NumberField, TimeField } from '../meters/MeterInputs';
import { useMeterFields } from '../meters/useMeterFields';
import { SOURCES, usePlaceName, type ChannelItem, type NewChannel, type QuantityUnits } from './channels';
import { SECONDS, SPAN_UNITS, splitSpan } from './spans';

const BAD_REQUEST = 400;
/** The limits of the server, in seconds. */
const SHORTEST = 10;
const LONGEST = 31 * SECONDS.day;
const FIRST_SPAN = { count: 15, unit: 'minute' } as const;

export type ChannelEntry = NewChannel & { isActive: boolean };

interface Props {
  units: readonly QuantityUnits[];
  /** The channel that is being changed. It keeps its meter, its source and its unit. */
  edited?: ChannelItem;
  /** The sensor of the edited channel has left its place, so nobody can use this channel again. */
  isRemoved?: boolean;
  /** The channel that a sensor had at its last machine, and when it left. The new channel takes over what belongs to the sensor. */
  moved?: { channel: ChannelItem; removedAt: string };
  onSave: (entry: ChannelEntry) => Promise<unknown>;
  /** Starts again from the current state after another person has changed it. */
  onReload?: () => Promise<unknown>;
}

/** Finds a meter or a measurement in use, where the person may set up its channels. */
function MeterPicker({ value, onChange, status }: { value: Entry | null; onChange: (entry: Entry | null) => void; status: ReturnType<Form<string>['field']>['status'] }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const orgId = useOrgId();
  const find = useMemo(() => async (search: string): Promise<Entry[]> => {
    const query = { ...(search.trim() && { search: search.trim() }), pageSize: LARGEST_ANSWER };
    const params = { path: { orgId }, query };
    const [meters, measurements] = await Promise.all([
      unwrap(api.GET('/api/v1/orgs/{orgId}/meters', { params })),
      unwrap(api.GET('/api/v1/orgs/{orgId}/measurements', { params })),
    ]);
    const isUsable = ({ isActive, facilityId }: { isActive: boolean; facilityId: string }) => (
      isActive && isAllowedIn(account, 'ManageWorkOrders', facilityId)
    );
    const ofMeters = meters.items.filter(isUsable);
    const ofMeasurements = measurements.items.filter(isUsable);
    // Many meters leave half of the places to the measurements, or more when there are fewer meters.
    const places = Math.max(LARGEST_ANSWER / 2, LARGEST_ANSWER - ofMeters.length);
    const chosen = ofMeasurements.slice(0, places);
    return [...ofMeters.slice(0, LARGEST_ANSWER - chosen.length), ...chosen]
      .map(({ id, name, unit }) => ({ id, label: `${name}, ${unit}` }));
  }, [orgId, account]);
  return (
    <RecordPicker
      label={t('channels.target')}
      placeholder={t('common.choose')}
      none={t('meters.none')}
      find={find}
      value={value}
      onChange={onChange}
      status={status}
      isRequired
    />
  );
}

/** Which source gives the values of a meter, in which unit and how often. */
export function ChannelForm({ units, edited, isRemoved = false, moved, onSave, onReload }: Props) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const placeName = usePlaceName();
  const fields = useMeterFields();
  const known = edited ?? moved?.channel;
  const [meter, setMeter] = useState<Entry | null>(null);
  const [isSubmeter, setIsSubmeter] = useState(edited?.isSubmeter ?? false);
  const [isActive, setIsActive] = useState(edited?.isActive ?? true);
  const span = known?.expectedSeconds ? splitSpan(known.expectedSeconds) : FIRST_SPAN;
  const form = useForm({
    initial: {
      meterId: edited?.meter.id ?? '',
      name: edited?.name ?? '',
      quantity: known?.quantity ?? '',
      unit: known?.unit ?? '',
      source: known?.source ?? 'Machine',
      sourceSystem: known?.sourceSystem ?? '',
      key: known?.key ?? '',
      every: span.count.toString(),
      everyUnit: span.unit,
      installedAt: moved ? fields.now : '',
    },
    required: ({ source }) => [
      'meterId', 'name', 'quantity', 'unit', 'source',
      ...(source === 'Manual' ? [] : ['sourceSystem', 'key', 'every', ...(moved ? ['installedAt'] as const : [])] as const),
    ],
    serverNames: { every: 'expectedSeconds' },
    submit: async (values) => {
      const quantity = units.find((one) => one.quantity === values.quantity)?.quantity ?? edited?.quantity;
      const source = oneOf(SOURCES, values.source);
      if (!quantity || !source) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { quantity: ['required'] });
      }

      const isManual = source === 'Manual';
      const expectedSeconds = Number(values.every) * SECONDS[oneOf(SPAN_UNITS, values.everyUnit) ?? 'second'];
      if (!isManual) {
        fields.check(['every', 'installedAt']);
        if (expectedSeconds < SHORTEST || expectedSeconds > LONGEST) {
          throw new ApiError(BAD_REQUEST, 'validation.failed', { expectedSeconds: ['invalid'] });
        }
      }

      const installedAt = isManual || !values.installedAt ? null : fields.instantFrom('installedAt', values.installedAt);
      if (moved && installedAt && Date.parse(installedAt) < Date.parse(moved.removedAt)) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { installedAt: ['invalid'] });
      }

      await onSave({
        meterId: values.meterId,
        name: values.name.trim(),
        quantity,
        unit: values.unit,
        source,
        sourceSystem: isManual ? null : values.sourceSystem.trim(),
        key: isManual ? null : values.key.trim(),
        expectedSeconds: isManual ? null : expectedSeconds,
        isSubmeter,
        isActive,
        ...(installedAt && { installedAt }),
      });
    },
  });
  const { quantity, source } = form.values;
  const signs = units.find((one) => one.quantity === quantity)?.units ?? [];
  const isUnsaved = form.isUnsaved || isSubmeter !== (edited?.isSubmeter ?? false) || isActive !== (edited?.isActive ?? true);
  return (
    <>
      <UnsavedChanges isUnsaved={isUnsaved && !form.isPending} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('channels.channel')} help={t(edited ? 'channels.stays' : 'channels.channelHelp')}>
            {edited && <Text>{`${edited.meter.name}, ${t(`channels.quantities.${edited.quantity}`)}, ${edited.unit}`}</Text>}
            {!edited && (
              <MeterPicker
                value={meter}
                onChange={(next) => {
                  setMeter(next);
                  form.set('meterId', next?.id ?? '');
                }}
                status={form.field('meterId').status}
              />
            )}
            <TextInput {...form.field('name')} label={t('locations.name')} />
            {!edited && (
              <>
                <Selector
                  {...form.field('quantity')}
                  label={t('channels.quantity')}
                  placeholder={t('common.choose')}
                  options={units.map((one) => ({ value: one.quantity, label: t(`channels.quantities.${one.quantity}`) }))}
                  onChange={(value) => {
                    form.set('quantity', value);
                    // Each quantity has units of its own.
                    form.set('unit', '');
                  }}
                  hasSearch
                />
                <Selector
                  {...form.field('unit')}
                  label={t('meters.unit')}
                  description={t('channels.unitHelp')}
                  placeholder={t(quantity ? 'common.choose' : 'channels.quantityFirst')}
                  options={signs.map((value) => ({ value, label: value }))}
                  hasSearch
                />
              </>
            )}
          </SettingsGroup>
          <SettingsGroup title={t('channels.source')} help={t('channels.sourceHelp')}>
            {edited && <Text>{[t(`channels.sources.${edited.source}`), edited.sourceSystem, edited.key].filter(Boolean).join(', ')}</Text>}
            {!edited && (
              <Selector
                {...form.field('source')}
                label={t('channels.source')}
                options={SOURCES.map((value) => ({ value, label: t(`channels.sources.${value}`) }))}
              />
            )}
            {!edited && source !== 'Manual' && (
              <>
                <TextInput {...form.field('sourceSystem')} label={t('channels.system')} description={t('channels.systemHelp')} />
                <TextInput {...form.field('key')} label={t('channels.key')} description={t('channels.keyHelp')} />
                <TimeField
                  name="installedAt"
                  label={t('channels.installedAt')}
                  description={moved
                    ? t('channels.leftAt', { place: placeName(moved.channel.meter), time: dateTime(moved.removedAt) })
                    : t('channels.installedHelp')}
                  field={form.field('installedAt')}
                  fields={fields}
                />
              </>
            )}
            {source === 'Manual' && <Text>{t('channels.manualHelp')}</Text>}
            {source !== 'Manual' && (
              <>
                <NumberField
                  name="every"
                  label={t('channels.every')}
                  description={t('channels.everyHelp')}
                  field={form.field('every')}
                  fields={fields}
                  isInteger
                />
                <Selector
                  {...form.field('everyUnit')}
                  label={t('channels.everyUnit')}
                  options={SPAN_UNITS.map((value) => ({ value, label: t(`channels.spans.${value}`) }))}
                />
              </>
            )}
          </SettingsGroup>
          <SettingsGroup title={t('channels.counting')} help={t('channels.submeterHelp')}>
            <CheckboxInput label={t('channels.isSubmeter')} value={isSubmeter} onChange={setIsSubmeter} />
            {edited && !isRemoved && <CheckboxInput label={t('channels.inUse')} value={isActive} onChange={setIsActive} />}
            {isRemoved && <Text>{t('channels.staysOut')}</Text>}
          </SettingsGroup>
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
