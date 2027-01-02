import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { Text } from '@astryxdesign/core/Text';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ChangeHistory } from '../../shell/ChangeHistory';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { DetailColumns } from '../../shell/DetailColumns';
import { MoreActions } from '../../shell/MoreActions';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SampleMark } from '../../shell/SampleMark';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { HALF_FOR_LABELS } from '../../shell/labelWidth';
import { sampleName } from '../../shell/samples';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { AssetCompliance } from '../controls/AssetCompliance';
import { PlaceCenter } from '../fieldRules/PlaceCenter';
import { signalsAddress } from '../machines/machines';
import { AssetMaintenance } from '../maintenance/AssetMaintenance';
import { AssetManuals } from '../manuals/AssetManuals';
import { MeasurementsHere } from '../measurements/MeasurementsHere';
import { partsOfAssetAddress } from '../parts/parts';
import { healthAddress } from '../reliability/health';
import { productionAddress } from '../reliability/production';
import { downtimeAddress } from '../reliability/reliability';
import { newRequestAddress } from '../requests/requests';
import { newWorkOrderAddress } from '../workOrders/workOrders';
import { AssetFiles } from './AssetFiles';
import { AssetLife } from './AssetLife';
import { AssetTable } from './AssetList';
import { HealthNow, NextMaintenance, OpenWork } from './AssetOutlook';
import { CriticalitySign } from './AssetSigns';
import { BackInUseDialog } from './BackInUseDialog';
import { OperatingState } from './OperatingState';
import { OperatingStatusForm } from './OperatingStatusForm';
import { Waiting } from './Waiting';
import {
  assetAction, assetAddress, copyAddress, editAddress, labelAddress, oneOf, partAddress, placeName, useAsset, useAssetHistory, useOrgId, useParts, useRefreshAssets,
  type AssetDetails,
} from './assets';
import { useWriteValue } from './useWriteValue';

type Value = components['schemas']['AssetAttributeItem'];

const TABS = [
  'technical', 'service', 'life', 'parts', 'maintenance', 'measurements', 'compliance', 'files', 'history',
] as const;

function Values({ values }: { values: Value[] }) {
  const write = useWriteValue();
  return (
    <MetadataList label={HALF_FOR_LABELS}>
      {values.map((value) => <MetadataListItem key={value.definitionId} label={value.label}>{write(value)}</MetadataListItem>)}
    </MetadataList>
  );
}

function Deactivate({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const refresh = useRefreshAssets();
  const path = { orgId: useOrgId(), id: asset.id };
  const { data: parts, error } = useParts(asset.id);
  const active = parts?.filter(({ isActive }) => isActive).length;
  const deactivate = () => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/deactivate', {
    params: { path }, body: { version: asset.version },
  })).finally(refresh);
  return (
    <>
      <ProblemBanner error={error} />
      {!parts && !error && <Spinner label={t('common.loading')} />}
      {active !== undefined && active > 0 && <Text color="secondary">{t('assets.partsFirst', { count: active })}</Text>}
      {active === 0 && <HStack><ConfirmButton label={t('assets.deactivate')} question={t('assets.question')} onConfirm={deactivate} /></HStack>}
    </>
  );
}

function PutBack({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const [isOpen, setIsOpen] = useState(false);
  return (
    <>
      <HStack><Button label={t('assetLife.putBack')} onClick={() => setIsOpen(true)} /></HStack>
      {isOpen && <BackInUseDialog asset={asset} onClose={() => setIsOpen(false)} />}
    </>
  );
}

function Technical({ asset, canManage }: { asset: AssetDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { brand, model, serialNumber, attributes, otherAttributes, isActive, isSample } = asset;
  return (
    <VStack gap={6}>
      <SettingsGroup title={t('assets.technical')}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('assets.brand')}>{brand ?? '–'}</MetadataListItem>
          <MetadataListItem label={t('assets.model')}>{model ?? '–'}</MetadataListItem>
          <MetadataListItem label={t('assets.serialNumber')}>{serialNumber ?? '–'}</MetadataListItem>
        </MetadataList>
        {attributes.length > 0 && <Values values={attributes} />}
      </SettingsGroup>
      {otherAttributes.length > 0 && (
        <SettingsGroup title={t('assets.otherValues')} help={t('assets.otherValuesHelp')}><Values values={otherAttributes} /></SettingsGroup>
      )}
      {canManage && <PlaceCenter target="Asset" id={asset.id} />}
      {canManage && (
        <SettingsGroup title={t('assets.operation')} help={t(isActive ? 'assets.operationHelp' : 'assets.inactiveHelp')}>
          <OperatingStatusForm asset={asset} />
          {isActive && <Deactivate asset={asset} />}
          {!isActive && !isSample && <PutBack asset={asset} />}
        </SettingsGroup>
      )}
    </VStack>
  );
}

function Service({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const { day } = useDates();
  const write = (value: string | null) => (value ? day(value) : '–');
  return (
    <VStack gap={6}>
      <SettingsGroup title={t('assets.service')}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('assets.installedOn')}>{write(asset.installedOn)}</MetadataListItem>
          <MetadataListItem label={t('assets.warrantyStartsOn')}>{write(asset.warrantyStartsOn)}</MetadataListItem>
          <MetadataListItem label={t('assets.warrantyEndsOn')}>{write(asset.warrantyEndsOn)}</MetadataListItem>
        </MetadataList>
      </SettingsGroup>
      <SettingsGroup title={t('assets.people')} help={t('assets.peopleHelp')}>
        <MetadataList label={HALF_FOR_LABELS}>
          <MetadataListItem label={t('departments.department')}>{asset.departmentName ?? '–'}</MetadataListItem>
          {(['responsible', 'maintainer', 'inspector'] as const).map((task) => (
            <MetadataListItem key={task} label={t(`assets.${task}`)}>{asset[task]?.name ?? t('people.nobody')}</MetadataListItem>
          ))}
        </MetadataList>
      </SettingsGroup>
    </VStack>
  );
}

function Parts({ asset, canManage }: { asset: AssetDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { data, error } = useParts(asset.id);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {canManage && asset.isActive && <HStack><Button label={t('assets.addPart')} href={partAddress(asset.id)} /></HStack>}
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.length === 0 && <EmptyState title={t('assets.noParts')} />}
      {data && data.length > 0 && <AssetTable label={t('assets.parts')} items={data} />}
    </VStack>
  );
}

function History({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useAssetHistory(id, useAddressFilter().page);
  return <ChangeHistory label={t('assets.history')} data={data} error={error} textOf={(action) => t(`assets.${assetAction(action)}`)} />;
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const panelId = useId();
  const address = useAddressFilter();
  const tab = oneOf(TABS, address.text('tab')) ?? 'technical';
  const canManage = isAllowedIn(account, 'ManageAssets', asset.facilityId);
  const { id, code, name, path, parent, categoryName, criticality, isActive, isSample } = asset;
  const canReport = isActive && isAllowedIn(account, 'CreateRequests', asset.facilityId);
  const canOrder = isActive && isAllowedIn(account, 'ManageWorkOrders', asset.facilityId);
  return (
    <Page
      title={name}
      actions={(
        <>
          {canOrder && <Button variant="primary" label={t('workOrders.new')} href={newWorkOrderAddress(id)} />}
          {canReport && !canOrder && <Button variant="primary" label={t('requests.report')} href={newRequestAddress(id)} />}
          <MoreActions
            items={[
              canManage && { label: t('departments.edit'), href: editAddress(id), isButton: true },
              { label: t('assets.all'), href: '/assets' },
            ]}
            menu={[
              canReport && canOrder && { label: t('requests.report'), href: newRequestAddress(id) },
              { label: t('reliability.downtimes'), href: downtimeAddress(id) },
              { label: t('health.title'), href: healthAddress(id) },
              { label: t('production.title'), href: productionAddress(id) },
              { label: t('machines.signals'), href: signalsAddress(id) },
              isAllowedIn(account, 'ViewStock', asset.facilityId) && { label: t('parts.ofAsset'), href: partsOfAssetAddress(id) },
              { label: t('labels.label'), href: labelAddress(id) },
              canManage && { label: t('assets.copy'), href: copyAddress(id) },
            ]}
          />
        </>
      )}
    >
      <DetailColumns
        facts={(
          <MetadataList label={HALF_FOR_LABELS}>
            <MetadataListItem label={t('locations.code')}>{code}</MetadataListItem>
            <MetadataListItem label={t('assets.place')}>{placeName(path)}</MetadataListItem>
            {parent && <MetadataListItem label={t('assets.parent')}><Link href={assetAddress(parent.id)}>{sampleName(t, parent)}</Link></MetadataListItem>}
            <MetadataListItem label={t('categories.category')}>{categoryName}</MetadataListItem>
            <MetadataListItem label={t('assets.operatingStatus')}><OperatingState asset={asset} /></MetadataListItem>
            <MetadataListItem label={t('health.title')}><HealthNow id={id} /></MetadataListItem>
            {isActive && <MetadataListItem label={t('maintenance.next')}><NextMaintenance id={id} /></MetadataListItem>}
            {isAllowedIn(account, 'ViewWorkOrders', asset.facilityId) && (
              <MetadataListItem label={t('assets.openWork')}><OpenWork id={id} /></MetadataListItem>
            )}
            <MetadataListItem label={t('assets.criticality')}><CriticalitySign criticality={criticality} /></MetadataListItem>
            <MetadataListItem label={t('locations.state')}>
              <HStack gap={1} wrap="wrap">
                <Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'assets.active' : 'assets.inactive')} />
                {isSample && <SampleMark />}
              </HStack>
            </MetadataListItem>
          </MetadataList>
        )}
      >
        <TabList role="tablist" aria-label={t('assets.sections')} value={tab} onChange={(value) => address.change('tab', value)} hasDivider>
          {TABS.map((value) => <Tab key={value} value={value} label={t(`assets.${value}`)} panelId={panelId} />)}
        </TabList>
        <VStack id={panelId} role="tabpanel" aria-label={t(`assets.${tab}`)}>
          {tab === 'technical' && <Technical asset={asset} canManage={canManage} />}
          {tab === 'service' && <Service asset={asset} />}
          {tab === 'life' && <AssetLife asset={asset} />}
          {tab === 'parts' && <Parts asset={asset} canManage={canManage} />}
          {tab === 'maintenance' && (
            <AssetMaintenance id={id} isActive={isActive} canPlan={isAllowedIn(account, 'ManageWorkOrders', asset.facilityId)} />
          )}
          {tab === 'measurements' && (
            <MeasurementsHere place={{ asset: id }} canAdd={isActive && isAllowedIn(account, 'ManageWorkOrders', asset.facilityId)} />
          )}
          {tab === 'compliance' && <AssetCompliance asset={asset} />}
          {tab === 'files' && (
            <VStack gap={6}>
              <AssetFiles id={id} canManage={canManage} />
              <AssetManuals assetId={id} canAsk={isActive && isAllowedIn(account, 'ManageWorkOrders', asset.facilityId)} />
            </VStack>
          )}
          {tab === 'history' && <History id={id} />}
        </VStack>
      </DetailColumns>
    </Page>
  );
}

/** The card of one asset. The open section stands in the address. */
export default function AssetPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}
