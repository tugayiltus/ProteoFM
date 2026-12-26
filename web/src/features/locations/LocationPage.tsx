import { Badge } from '@astryxdesign/core/Badge';
import { BreadcrumbItem, Breadcrumbs } from '@astryxdesign/core/Breadcrumbs';
import { Button } from '@astryxdesign/core/Button';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack } from '@astryxdesign/core/Stack';
import { useMutation } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowed, isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { namedOption } from '../../shell/samples';
import { useSignedIn } from '../../shell/useSignedIn';
import { LocationForm, type LocationValues } from './LocationForm';
import {
  KINDS_BELOW, locationAddress, NEW, newLocationAddress, useDeactivationImpact, useLocationDetails, useLocationTree, useOrgId, useRefresh, wayTo,
  type LocationDetails, type LocationItem,
} from './locations';

const ListLink = () => <Link href="/locations">{useTranslation().t('locations.all')}</Link>;

function Loading({ error }: { error: Error | null }) {
  const { t } = useTranslation();
  return (
    <Page title={t('locations.title')} actions={<ListLink />}>
      {error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />}
    </Page>
  );
}

function Path({ steps }: { steps: { id: string; name: string }[] }) {
  const { t } = useTranslation();
  return (
    <Breadcrumbs label={t('locations.path')}>
      {steps.map(({ id, name }) => <BreadcrumbItem key={id} href={locationAddress(id)}>{name}</BreadcrumbItem>)}
    </Breadcrumbs>
  );
}

/** A new location below the given one, or a new site. */
function NewLocation({ parent }: { parent?: LocationDetails }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const refresh = useRefresh();
  const orgId = useOrgId();
  const { organization } = useSignedIn();
  const kinds = parent ? KINDS_BELOW[parent.kind] : (['Facility'] as const);
  const create = async (body: LocationValues) => {
    const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/locations', { params: { path: { orgId } }, body }));
    await refresh();
    await navigate(locationAddress(id), { replace: true });
  };
  return (
    <Page title={t(parent ? 'locations.newLocation' : 'locations.newSite')} actions={<ListLink />}>
      {parent && <Path steps={parent.path} />}
      <LocationForm
        kinds={kinds}
        initial={{
          kind: kinds[0] ?? 'Area', parentId: parent?.id ?? null, code: '', name: '', timeZone: parent ? null : organization.timeZone,
        }}
        onSave={create}
      />
    </Page>
  );
}

function NewLocationBelow({ parentId }: { parentId: string }) {
  const { data: parent, error } = useLocationDetails(parentId);
  return parent ? <NewLocation parent={parent} /> : <Loading error={error} />;
}

/** The active places of the same site that can hold the location. Its present place is always one of them. */
function placesFor(t: TFunction, items: LocationItem[], location: LocationDetails) {
  const byId = new Map(items.map((item) => [item.id, item]));
  return items.flatMap((item) => {
    const way = wayTo(byId, item);
    const fits = item.facilityId === location.facilityId && KINDS_BELOW[item.kind].includes(location.kind)
      && (item.isActive || item.id === location.parentId) && !way.some(({ id }) => id === location.id);
    return fits ? [namedOption(t, { ...item, name: way.map(({ name }) => name).join(' / ') })] : [];
  });
}

function Changes({ location, onSaved }: { location: LocationDetails; onSaved: () => void }) {
  const { data: items, error } = useLocationTree();
  const { t } = useTranslation();
  const refresh = useRefresh();
  const path = { orgId: useOrgId(), id: location.id };
  // The inputs start from this state. A newer one from the server never replaces what the person typed.
  const [start, setStart] = useState(location);
  const isChangedByOthers = (['name', 'code', 'parentId', 'timeZone'] as const).some((field) => start[field] !== location[field]);
  const save = async ({ kind: _fixed, ...values }: LocationValues) => {
    const { version } = isChangedByOthers ? start : location;
    setStart(await unwrap(api.PUT('/api/v1/orgs/{orgId}/locations/{id}', { params: { path }, body: { ...values, version } })));
    onSaved();
    await refresh();
  };
  if (!items) {
    return error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />;
  }

  return (
    <LocationForm
      key={start.version}
      initial={start}
      {...(location.kind !== 'Facility' && { parents: placesFor(t, items, location) })}
      onSave={save}
    />
  );
}

function Deactivate({ location }: { location: LocationDetails }) {
  const { t } = useTranslation();
  const refresh = useRefresh();
  const path = { orgId: useOrgId(), id: location.id };
  const { data: impact, error } = useDeactivationImpact(location.id);
  const deactivate = () => unwrap(api.POST('/api/v1/orgs/{orgId}/locations/{id}/deactivate', {
    params: { path }, body: { version: location.version },
  })).finally(refresh);
  return (
    <>
      <ProblemBanner error={error} />
      {impact && (
        <HStack>
          <ConfirmButton
            label={t('locations.deactivate')}
            question={[
              t('locations.impact', { count: impact.activeLocations }),
              t('locations.assetsStay', { count: impact.activeAssets }),
            ].join(' ')}
            onConfirm={deactivate}
          />
        </HStack>
      )}
    </>
  );
}

function Activate({ location }: { location: LocationDetails }) {
  const { t } = useTranslation();
  const refresh = useRefresh();
  const path = { orgId: useOrgId(), id: location.id };
  const action = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/orgs/{orgId}/locations/{id}/activate', { params: { path }, body: { version: location.version } })),
    onSettled: refresh,
  });
  return (
    <>
      <ProblemBanner error={action.error} />
      <HStack><Button label={t('locations.activate')} isLoading={action.isPending} onClick={() => action.mutate()} /></HStack>
    </>
  );
}

function OneLocation({ location }: { location: LocationDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [isSaved, setIsSaved] = useState(false);
  const { id, kind, code, name, timeZone, isActive, isSample, facilityId } = location;
  const mayChange = isAllowedIn(account, 'ManageLocations', facilityId);
  // A site as a whole belongs to the organization, not to the people who run it.
  const maySwitch = kind === 'Facility' ? isAllowed(account, 'ManageLocations') : mayChange;
  return (
    <Page
      title={name}
      actions={(
        <>
          {mayChange && isActive && <Button label={t('locations.addBelow')} href={newLocationAddress(id)} />}
          <ListLink />
        </>
      )}
    >
      {location.path.length > 1 && <Path steps={location.path.slice(0, -1)} />}
      {isSaved && <Done text={t('common.saved')} />}
      {mayChange && <Changes location={location} onSaved={() => setIsSaved(true)} />}
      <SettingsGroup title={t('locations.state')} help={t('locations.stateHelp')}>
        <MetadataList>
          <MetadataListItem label={t('locations.kind')}>{t(`locations.${kind}`)}</MetadataListItem>
          {!mayChange && <MetadataListItem label={t('locations.code')}>{code}</MetadataListItem>}
          {!mayChange && timeZone && <MetadataListItem label={t('locations.timeZone')}>{timeZone}</MetadataListItem>}
          <MetadataListItem label={t('locations.state')}>
            <HStack gap={1} wrap="wrap">
              <Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'locations.active' : 'locations.inactive')} />
              {isSample && <SampleMark />}
            </HStack>
          </MetadataListItem>
        </MetadataList>
        {maySwitch && (isActive ? <Deactivate location={location} /> : <Activate location={location} />)}
      </SettingsGroup>
    </Page>
  );
}

function ExistingLocation({ id }: { id: string }) {
  const { data: location, error } = useLocationDetails(id);
  return location ? <OneLocation location={location} /> : <Loading error={error} />;
}

/** One location: `/locations/:id`, or `/locations/new` with the location above it as `parent`. */
export default function LocationPage() {
  const { id = NEW } = useParams();
  const [address] = useSearchParams();
  const parentId = address.get('parent');
  if (id !== NEW) {
    return <ExistingLocation key={id} id={id} />;
  }

  return parentId ? <NewLocationBelow key={parentId} parentId={parentId} /> : <NewLocation key={NEW} />;
}
