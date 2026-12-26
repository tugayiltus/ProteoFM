import { Button } from '@astryxdesign/core/Button';
import { NumberInput } from '@astryxdesign/core/NumberInput';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, ApiError, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useOrgId } from '../assets/assets';
import { PositionProblemBanner } from './PositionProblemBanner';
import { measurePosition } from './position';
import { useNumberEntries } from './useNumberEntries';

type Center = components['schemas']['PlaceCenterDetails'];

const ADDRESSES = {
  Facility: '/api/v1/orgs/{orgId}/locations/{id}/center',
  Asset: '/api/v1/orgs/{orgId}/assets/{id}/center',
} as const;
const BAD_REQUEST = 400;
const LARGEST_LATITUDE = 90;
const LARGEST_LONGITUDE = 180;
/** About one decimeter. No device knows its place better. */
const DECIMALS = 6;
const shorten = (value: number) => Number(value.toFixed(DECIMALS));

interface Place { target: keyof typeof ADDRESSES; id: string }

function CenterDialog({ target, id, center, onRefresh, onClose }: Place & { center: Center; onRefresh: () => Promise<unknown>; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  // A newer center from the server never replaces what the person typed.
  const [start] = useState(center);
  const [{ latitude, longitude }, setValues] = useState(start);
  const measure = useMutation({
    mutationFn: measurePosition,
    onSuccess: (position) => setValues((current) => ({ ...current, latitude: shorten(position.latitude), longitude: shorten(position.longitude) })),
  });
  const { watch, requireReadable } = useNumberEntries();
  const save = useMutation({
    mutationFn: async () => {
      requireReadable();
      if (latitude === null || longitude === null) {
        const absent = Object.entries({ latitude, longitude }).filter(([, value]) => value === null);
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(absent.map(([name]) => [name, ['required']])));
      }

      const body = { version: start.version, latitude, longitude };
      await sendOnce([orgId, target, id, 'center', body], (headers) => unwrap(api.PUT(ADDRESSES[target], { params: { path: { orgId, id } }, body, headers })));
      await onRefresh();
      onClose();
    },
  });
  const missing = (name: 'latitude' | 'longitude', value: number | null) =>
    value === null && save.error instanceof ApiError && save.error.fields[name]?.[0] === 'required'
      ? { status: { type: 'error' as const, message: t('fieldError.required') } } : {};
  return (
    <EditDialog
      title={t('fieldRules.setCenter')}
      error={save.error}
      isUnsaved={!save.isPending && (latitude !== start.latitude || longitude !== start.longitude)}
      isSaving={save.isPending}
      onSave={() => save.mutate()}
      onReload={() => void onRefresh()}
      onClose={onClose}
    >
      <Unconfirmed error={save.error} />
      <PositionProblemBanner error={measure.error} />
      <HStack gap={3} wrap="wrap">
        <NumberInput
          label={t('fieldRules.latitude')} value={latitude} min={-LARGEST_LATITUDE} max={LARGEST_LATITUDE} step={null} isRequired
          onChange={(value) => setValues((current) => ({ ...current, latitude: value }))}
          onEntryErrorChange={watch('latitude')} {...missing('latitude', latitude)}
        />
        <NumberInput
          label={t('fieldRules.longitude')} value={longitude} min={-LARGEST_LONGITUDE} max={LARGEST_LONGITUDE} step={null} isRequired
          onChange={(value) => setValues((current) => ({ ...current, longitude: value }))}
          onEntryErrorChange={watch('longitude')} {...missing('longitude', longitude)}
        />
      </HStack>
      <HStack>
        <Button label={t('fieldRules.useMyPosition')} isLoading={measure.isPending} onClick={() => measure.mutate()} />
      </HStack>
      {measure.data && (
        <Text role="status" type="supporting">{t('fieldRules.measuredHere', { accuracy: Math.ceil(measure.data.accuracyMeters) })}</Text>
      )}
    </EditDialog>
  );
}

/** Where a site or an asset is. A rule about the place measures the distance from here. The radius belongs to the rule. */
export function PlaceCenter({ target, id }: Place) {
  const { t, i18n } = useTranslation();
  const orgId = useOrgId();
  const client = useQueryClient();
  const queryKey = ['orgs', orgId, 'centers', target, id];
  const { data, error } = useQuery({
    queryKey,
    queryFn: ({ signal }) => unwrap(api.GET(ADDRESSES[target], { params: { path: { orgId, id } }, signal })),
  });
  const [isOpen, setIsOpen] = useState(false);
  const write = (value: number) => new Intl.NumberFormat(i18n.language, { maximumFractionDigits: DECIMALS }).format(value);
  const hasCenter = data && data.latitude !== null && data.longitude !== null;
  return (
    <SettingsGroup title={t('fieldRules.center')} help={t(`fieldRules.centerHelp.${target}`)}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <>
          <Text>
            {hasCenter
              ? t('fieldRules.centerAt', { latitude: write(data.latitude ?? 0), longitude: write(data.longitude ?? 0) })
              : t('fieldRules.noCenter')}
          </Text>
          <HStack><Button label={t('fieldRules.setCenter')} onClick={() => setIsOpen(true)} /></HStack>
        </>
      )}
      {data && isOpen && (
        <CenterDialog
          target={target} id={id} center={data}
          onRefresh={() => client.invalidateQueries({ queryKey })} onClose={() => setIsOpen(false)}
        />
      )}
    </SettingsGroup>
  );
}
