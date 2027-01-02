import { Badge } from '@astryxdesign/core/Badge';
import { Banner } from '@astryxdesign/core/Banner';
import { BreadcrumbItem, Breadcrumbs } from '@astryxdesign/core/Breadcrumbs';
import { Button } from '@astryxdesign/core/Button';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { MoreMenu } from '@astryxdesign/core/MoreMenu';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { useMutation } from '@tanstack/react-query';
import type { TFunction } from 'i18next';
import { useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowed, isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { namedOption } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import { PlaceCenter } from '../fieldRules/PlaceCenter';
import { MeasurementsHere } from '../measurements/MeasurementsHere';
import { newRequestAtAddress } from '../requests/requests';
import { newWorkOrderAtAddress } from '../workOrders/workOrders';
import { CopyDialog } from './CopyLocation';
import { LocationForm, type LocationValues } from './LocationForm';
import { AssetsHere, Below, History, LocationFiles, WorkHere } from './LocationSections';
import { ListLink, WaitingForLocation } from './WaitingForLocation';
import {
  KINDS_BELOW, locationAddress, locationLabelAddress, NEW, newLocationAddress, useDeactivationImpact, useLocationDetails, useLocationTree, useOrgId,
  useRefresh, wayTo,
  type LocationDetails, type LocationItem,
} from './locations';

const TABS = ['details', 'below', 'assets', 'measurements', 'openWork', 'pastWork', 'files', 'history'] as const;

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
  return parent ? <NewLocation parent={parent} /> : <WaitingForLocation error={error} />;
}

/** The active places of the same site that can hold the location. Its present place is always one of them. */
function placesFor(t: TFunction, items: LocationItem[], location: LocationDetails) {
  const byId = new Map(items.map((item) => [item.id, item]));
  return items.flatMap((item) => {
    const way = wayTo(byId, item);
    const fits = item.facilityId === location.facilityId && KINDS_BELOW[item.kind].includes(location.kind)
      && (item.isActive || item.id === location.parentId) && !way.some(({ id }) => id === location.id);
    return fits ? [namedOption(t, { ...item, name: way.map(({ name }) => name).join(' › ') })] : [];
  });
}

function Changes({ location, onCancel }: { location: LocationDetails; onCancel: () => void }) {
  const { data: items, error } = useLocationTree();
  const { t } = useTranslation();
  const refresh = useRefresh();
  const { refetch } = useLocationDetails(location.id);
  const path = { orgId: useOrgId(), id: location.id };
  const [isSaved, setIsSaved] = useState(false);
  // The inputs start from this state. A newer one from the server never replaces what the person typed.
  const [start, setStart] = useState(location);
  const isChangedByOthers = (['name', 'code', 'parentId', 'timeZone'] as const).some((field) => start[field] !== location[field]);
  const save = async ({ kind: _fixed, ...values }: LocationValues) => {
    const { version } = isChangedByOthers ? start : location;
    setStart(await unwrap(api.PUT('/api/v1/orgs/{orgId}/locations/{id}', { params: { path }, body: { ...values, version } })));
    setIsSaved(true);
    await refresh();
  };
  const reload = async () => {
    // When the reading fails, the entries stay.
    const { data } = await refetch({ throwOnError: true });
    if (data) {
      setStart(data);
      setIsSaved(false);
      await refresh();
    }
  };
  if (!items) {
    return error ? <ProblemBanner error={error} /> : <Spinner label={t('common.loading')} />;
  }

  return (
    <LocationForm
      key={start.version}
      initial={start}
      {...(location.kind !== 'Facility' && { parents: placesFor(t, items, location) })}
      isSaved={isSaved}
      onSave={save}
      onCancel={onCancel}
      onReload={reload}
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
      {!impact && !error && <Spinner label={t('common.loading')} />}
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

/** What belongs to the location itself: its facts, and the inputs for people who may change them and ask for them. */
function General({ location }: { location: LocationDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const [isEditing, setIsEditing] = useState(false);
  const edit = useRef<HTMLButtonElement>(null);
  useFocusAfter(isEditing, edit);
  const { kind, code, timeZone, isActive, facilityId } = location;
  const mayChange = isAllowedIn(account, 'ManageLocations', facilityId);
  // A site as a whole belongs to the organization, not to the people who run it.
  const maySwitch = kind === 'Facility' ? isAllowed(account, 'ManageLocations') : mayChange;
  return (
    <VStack gap={6}>
      <MetadataList label={HALF_FOR_LABELS}>
        <MetadataListItem label={t('locations.kind')}>{t(`locations.${kind}`)}</MetadataListItem>
        <MetadataListItem label={t('locations.code')}>{code}</MetadataListItem>
        {timeZone && <MetadataListItem label={t('locations.timeZone')}>{timeZone}</MetadataListItem>}
        <MetadataListItem label={t('locations.state')}>
          <Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'locations.active' : 'locations.inactive')} />
        </MetadataListItem>
      </MetadataList>
      {mayChange && !isEditing && <HStack><Button ref={edit} label={t('departments.edit')} onClick={() => setIsEditing(true)} /></HStack>}
      {mayChange && isEditing && <Changes location={location} onCancel={() => setIsEditing(false)} />}
      {mayChange && kind === 'Facility' && <PlaceCenter target="Facility" id={location.id} />}
      {maySwitch && (
        <SettingsGroup title={t('locations.state')} help={t('locations.stateHelp')}>
          {isActive ? <Deactivate location={location} /> : <Activate location={location} />}
        </SettingsGroup>
      )}
    </VStack>
  );
}

function OneLocation({ location }: { location: LocationDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const panelId = useId();
  const [isCopying, setIsCopying] = useState(false);
  const address = useAddressFilter();
  const { id, name, kind, isActive, isSample, facilityId } = location;
  const mayChange = isAllowedIn(account, 'ManageLocations', facilityId);
  // A copy of a site is a new site, and only somebody with rights in the whole organization adds one.
  const mayCopy = kind === 'Facility' ? isAllowed(account, 'ManageLocations') : mayChange;
  const seesAssets = isAllowedIn(account, 'ViewAssets', facilityId);
  const isShown = {
    assets: seesAssets,
    // A whole site has no single place where something could be measured.
    measurements: seesAssets && kind !== 'Facility',
  };
  const tabs = TABS.filter((value) => (value !== 'assets' && value !== 'measurements') || isShown[value]);
  const tab = oneOf(tabs, address.text('tab')) ?? 'details';
  // The address of the first section is shorter, so a click on it would count as leaving the page.
  const open = (value: string) => {
    if (value !== tab) {
      address.change('tab', value);
    }
  };
  // The first of them that the person may do is the main action. The other ones stand in the menu.
  const [main, ...others] = [
    ...(isActive && isAllowedIn(account, 'ManageWorkOrders', facilityId) ? [{ label: t('workOrders.new'), href: newWorkOrderAtAddress(id) }] : []),
    ...(isActive && isAllowedIn(account, 'CreateRequests', facilityId) ? [{ label: t('requests.report'), href: newRequestAtAddress(id) }] : []),
    ...(isActive && mayChange ? [{ label: t('locations.addBelow'), href: newLocationAddress(id) }] : []),
  ];
  return (
    <Page
      title={name}
      actions={(
        <>
          {main && <Button variant="primary" label={main.label} href={main.href} />}
          <MoreMenu
            label={t('people.actionsFor', { name })}
            items={[
              ...others,
              ...(mayCopy ? [{ label: t('locations.copyTitle'), onClick: () => setIsCopying(true) }] : []),
              { label: t('labels.label'), href: locationLabelAddress(id) },
            ]}
          />
          <ListLink />
        </>
      )}
    >
      {isCopying && <CopyDialog location={location} onClose={() => setIsCopying(false)} />}
      {location.path.length > 1 && <Path steps={location.path.slice(0, -1)} />}
      {isSample && <HStack><SampleMark /></HStack>}
      {!isActive && <Banner status="warning" container="card" title={t('locations.closed')} />}
      <TabList role="tablist" aria-label={t('locations.sections')} value={tab} onChange={open} hasDivider>
        {tabs.map((value) => <Tab key={value} value={value} label={t(`locations.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} role="tabpanel" aria-label={t(`locations.${tab}`)}>
        {tab === 'details' && <General location={location} />}
        {tab === 'below' && <Below id={id} />}
        {tab === 'assets' && <AssetsHere id={id} />}
        {tab === 'measurements' && (
          <MeasurementsHere place={{ location: id }} canAdd={isActive && isAllowedIn(account, 'ManageWorkOrders', facilityId)} />
        )}
        {(tab === 'openWork' || tab === 'pastWork') && <WorkHere key={tab} id={id} isOpen={tab === 'openWork'} />}
        {tab === 'files' && <LocationFiles id={id} canManage={mayChange} />}
        {tab === 'history' && <History id={id} />}
      </VStack>
    </Page>
  );
}

function ExistingLocation({ id }: { id: string }) {
  const { data: location, error } = useLocationDetails(id);
  return location ? <OneLocation location={location} /> : <WaitingForLocation error={error} />;
}

/** One location: `/locations/:id` with the open section in the address, or `/locations/new` with the location above it as `parent`. */
export default function LocationPage() {
  const { id = NEW } = useParams();
  const [address] = useSearchParams();
  const parentId = address.get('parent');
  if (id !== NEW) {
    return <ExistingLocation key={id} id={id} />;
  }

  return parentId ? <NewLocationBelow key={parentId} parentId={parentId} /> : <NewLocation key={NEW} />;
}
