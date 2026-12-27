import { MultiSelector } from '@astryxdesign/core/MultiSelector';
import { VStack } from '@astryxdesign/core/Stack';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { joined, parted } from './choices';
import { placeId, useZonePlaces } from './useZonePlaces';
import { useRefreshWorkforce, useSendWorkforce, type ServiceZoneItem } from './workforce';

/** A zone with its sites and places. A zone can reach over several sites. */
export function ZoneDialog({ site, zone, onClose }: { site: string; zone: ServiceZoneItem | null; onClose: () => void }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const formId = useId();
  const send = useSendWorkforce();
  const refresh = useRefreshWorkforce();
  const [start] = useState(zone);
  const { optionsFor, placeOf, error } = useZonePlaces();
  const form = useForm({
    initial: { name: start?.name ?? '', places: joined(start?.places.map(placeId) ?? [site]) },
    required: ['name', 'places'],
    submit: async (values) => {
      const content = { name: values.name.trim(), places: parted(values.places).map(placeOf) };
      await send(['zone', orgId, start?.id, start?.version, content], (headers) => (start
        ? unwrap(api.PUT('/api/v1/orgs/{orgId}/service-zones/{id}', {
          params: { path: { orgId, id: start.id } }, headers, body: { version: start.version, isActive: start.isActive, ...content },
        }))
        : unwrap(api.POST('/api/v1/orgs/{orgId}/service-zones', { params: { path: { orgId } }, headers, body: content }))));
      onClose();
    },
  });
  const { value, onChange, htmlName: _name, ...places } = form.field('places');
  return (
    <EditDialog
      title={t(start ? 'workforce.editZone' : 'workforce.addZone')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <Unconfirmed error={form.error} />
      <ProblemBanner error={error} />
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <MultiSelector
            {...places}
            label={t('workforce.zonePlaces')}
            description={t('workforce.zonePlacesHelp')}
            options={optionsFor(site, parted(value))}
            value={parted(value)}
            onChange={(next) => onChange(joined(next))}
            triggerDisplay="labels"
            hasSearch
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
