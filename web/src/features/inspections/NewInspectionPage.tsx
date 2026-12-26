import { Button } from '@astryxdesign/core/Button';
import { DateTimeInput } from '@astryxdesign/core/DateTimeInput';
import { Link } from '@astryxdesign/core/Link';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { ApiError } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { isClockTime, onlyInstantOf } from '../../shell/zonedTime';
import { AssetPicker, RecordPicker } from '../assets/RecordPicker';
import type { Entry } from '../assets/assets';
import { placesIn, useLocationTree, type LocationItem } from '../locations/locations';
import type { ProcedureEntry } from '../procedures/procedures';
import { useFindTargets } from '../workOrders/useFindTargets';
import { InspectionProcedurePicker } from './InspectionProcedurePicker';
import { inspectionAddress, INSPECTIONS_ADDRESS, useCreateInspection } from './inspections';

const BAD_REQUEST = 400;

/** What is inspected, with which form and by whom. */
function NewInspectionForm({ tree, site: firstSite }: { tree: LocationItem[]; site: string | null }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const navigate = useNavigate();
  const create = useCreateInspection();
  const [procedure, setProcedure] = useState<ProcedureEntry | null>(null);
  const [asset, setAsset] = useState<Entry | null>(null);
  const [person, setPerson] = useState<Entry | null>(null);
  // The field keeps a text that is no time to itself, so the form would send the value before it.
  const isWrongTime = useRef(false);
  const sites = tree.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ViewWorkOrders', id));
  /** Whoever plans at the site names somebody. A technician can only begin for themself. */
  const canName = (site: string) => isAllowedIn(account, 'ManageWorkOrders', site);
  const form = useForm({
    initial: { procedureId: '', facilityId: sites.find(({ id }) => id === firstSite)?.id ?? '', locationId: '', assetId: '', assigneeId: '', dueAt: '' },
    serverNames: { procedureId: 'procedure' },
    required: ({ facilityId }) => ['procedureId', 'facilityId', ...(canName(facilityId) ? ['assigneeId' as const] : [])],
    submit: async (values) => {
      const zone = tree.find(({ id }) => id === values.facilityId)?.timeZone ?? account.organization.timeZone;
      const dueAt = values.dueAt ? onlyInstantOf(values.dueAt, zone) : null;
      if (isWrongTime.current || (values.dueAt && dueAt === null)) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', { dueAt: [isWrongTime.current ? 'invalid' : 'clock_change'] });
      }

      const id = await create({
        facilityId: values.facilityId,
        locationId: values.locationId || null,
        assetId: values.assetId || null,
        // The version that the person has seen. A newer one that comes in between does not slip in.
        ...(procedure && { procedure: { procedureId: procedure.id, number: procedure.number } }),
        ...(canName(values.facilityId) && { assigneeId: values.assigneeId }),
        dueAt,
      });
      await navigate(id ? inspectionAddress(id) : INSPECTIONS_ADDRESS, { replace: true });
    },
  });
  const site = form.values.facilityId;
  const { findPeople } = useFindTargets(site);
  // Place, asset and people belong to the site.
  const changeSite = (value: string) => {
    form.set('facilityId', value);
    form.set('locationId', '');
    form.set('assetId', '');
    form.set('assigneeId', '');
    setAsset(null);
    setPerson(null);
  };
  const location = form.field('locationId');
  const { value: due, status: dueStatus } = form.field('dueAt');
  const zone = tree.find(({ id }) => id === site)?.timeZone;
  return (
    <>
      <UnsavedChanges isUnsaved={form.isUnsaved} />
      <ProblemBanner error={form.error} />
      <Unconfirmed error={form.error} />
      <form {...form.formProps}>
        <VStack gap={6}>
          <SettingsGroup title={t('workOrders.what')}>
            <InspectionProcedurePicker
              value={procedure}
              onChange={(next) => {
                setProcedure(next);
                form.set('procedureId', next?.id ?? '');
              }}
              status={form.field('procedureId').status}
            />
          </SettingsGroup>
          <SettingsGroup title={t('requests.where')} help={t('inspections.whereHelp')}>
            <Selector
              {...form.field('facilityId')}
              label={t('members.site')}
              placeholder={t('common.choose')}
              options={sites.map(({ id, name }) => ({ value: id, label: name }))}
              onChange={changeSite}
              hasSearch
            />
            {site && (
              <>
                <AssetPicker
                  label={t('requests.asset')}
                  placeholder={t('workOrders.noAsset')}
                  site={site}
                  value={asset}
                  onChange={(next) => {
                    setAsset(next);
                    form.set('assetId', next?.id ?? '');
                    if (next) {
                      // The server takes the place of the asset.
                      form.set('locationId', '');
                    }
                  }}
                  status={form.field('assetId').status}
                />
                <Selector
                  {...location}
                  label={t('assets.location')}
                  value={location.value || null}
                  placeholder={t(asset ? 'workOrders.placeOfAsset' : 'assets.inSite')}
                  options={placesIn(t, tree, site, null)}
                  onChange={(value) => form.set('locationId', value ?? '')}
                  hasClear
                  hasSearch
                />
              </>
            )}
          </SettingsGroup>
          {site && (
            <SettingsGroup title={t('inspections.whoWhen')} help={t(canName(site) ? 'inspections.whoWhenHelp' : 'inspections.forMyself')}>
              {canName(site) && (
                <RecordPicker
                  label={t('inspections.filledBy')}
                  placeholder={t('workOrders.findTechnician')}
                  none={t('people.none')}
                  find={findPeople}
                  value={person}
                  onChange={(next) => {
                    setPerson(next);
                    form.set('assigneeId', next?.id ?? '');
                  }}
                  status={form.field('assigneeId').status}
                  isRequired
                />
              )}
              <DateTimeInput
                label={t('workOrders.due')}
                {...(zone && { description: t('workOrders.dueHelp', { zone }) })}
                value={isClockTime(due) ? due : undefined}
                onChange={(next) => form.set('dueAt', next ?? '')}
                onEntryErrorChange={(error) => {
                  isWrongTime.current = error !== null;
                }}
                hasClear
                {...(dueStatus && { status: dueStatus })}
              />
            </SettingsGroup>
          )}
          <HStack><Button type="submit" label={t('inspections.create')} variant="primary" isLoading={form.isPending} /></HStack>
        </VStack>
      </form>
    </>
  );
}

/** An inspection that belongs to no work order. */
export default function NewInspectionPage() {
  const { t } = useTranslation();
  const { id } = useAddressFilter();
  const { data: tree, error } = useLocationTree();
  return (
    <Page title={t('inspections.new')} actions={<Link href={INSPECTIONS_ADDRESS}>{t('inspections.all')}</Link>}>
      <ProblemBanner error={error} />
      {!tree && !error && <Spinner label={t('common.loading')} />}
      {tree && <NewInspectionForm tree={tree} site={id('site')} />}
    </Page>
  );
}
