import { CheckboxList, CheckboxListItem } from '@astryxdesign/core/CheckboxList';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { EditDialog } from '../../shell/EditDialog';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useForm } from '../../shell/useForm';
import { useOrgId } from '../assets/assets';
import { placesIn, type LocationItem } from '../locations/locations';
import { useGuestServices, useRefreshGuestLinks, type CreatedGuestLink } from './guests';

/** A printed label works until somebody withdraws its link. */
const ALWAYS = 'always';
const DAYS = [1, 7, 30, 90, 365];
const SEPARATOR = ' ';

interface Props {
  /** The sites where the person may create links. */
  sites: { value: string; label: string }[];
  locations: LocationItem[];
  onCreated: (created: CreatedGuestLink) => void;
  onClose: () => void;
}

export function CreateGuestLinkDialog({ sites, locations, onCreated, onClose }: Props) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshGuestLinks();
  const formId = useId();
  const form = useForm({
    initial: { facilityId: sites.length === 1 ? sites[0]?.value ?? '' : '', locationId: '', definitionIds: '', validDays: ALWAYS },
    required: ['facilityId', 'definitionIds'],
    submit: async ({ facilityId, locationId, definitionIds, validDays }) => {
      onCreated(await unwrap(api.POST('/api/v1/orgs/{orgId}/guest-links', {
        params: { path: { orgId } },
        body: {
          facilityId,
          locationId: locationId || null,
          definitionIds: definitionIds.split(SEPARATOR),
          validDays: validDays === ALWAYS ? null : Number(validDays),
        },
      })));
      await refresh();
    },
  });
  const { facilityId, definitionIds } = form.values;
  const { data: services, error } = useGuestServices(facilityId);
  const site = form.field('facilityId');
  return (
    <EditDialog
      title={t('guests.addLink')}
      subtitle={t('guests.linksHelp')}
      error={form.error}
      isUnsaved={form.isUnsaved}
      isSaving={form.isPending}
      form={formId}
      onReload={() => void refresh()}
      onClose={onClose}
    >
      <form id={formId} {...form.formProps}>
        <VStack gap={4}>
          <Selector
            {...site}
            label={t('guests.site')}
            options={sites}
            hasSearch
            onChange={(next: string) => {
              site.onChange(next);
              // Neither the place nor the services of one site fit another one.
              form.set('locationId', '');
              form.set('definitionIds', '');
            }}
          />
          {facilityId && (
            <Selector
              {...form.field('locationId')}
              label={t('guests.room')}
              options={[{ value: '', label: t('guests.wholeSite') }, ...placesIn(t, locations, facilityId, null)]}
              hasSearch
            />
          )}
          <ProblemBanner error={error} />
          {facilityId && !services && !error && <Spinner label={t('common.loading')} />}
          {services?.length === 0 && <Text role="status">{t('guests.noServices')}</Text>}
          {services && services.length > 0 && (
            <CheckboxList
              {...form.field('definitionIds')}
              label={t('guests.services')}
              description={t('guests.servicesHelp')}
              value={definitionIds.split(SEPARATOR).filter(Boolean)}
              onChange={(ids) => form.set('definitionIds', ids.join(SEPARATOR))}
            >
              {services.map(({ id, name }) => <CheckboxListItem key={id} value={id} label={name} />)}
            </CheckboxList>
          )}
          <Selector
            {...form.field('validDays')}
            label={t('guests.validity')}
            options={[
              { value: ALWAYS, label: t('guests.always') },
              ...DAYS.map((count) => ({ value: String(count), label: t('guests.days', { count }) })),
            ]}
          />
        </VStack>
      </form>
    </EditDialog>
  );
}
