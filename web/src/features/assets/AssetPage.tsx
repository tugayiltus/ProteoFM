import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { MetadataList, MetadataListItem } from '@astryxdesign/core/MetadataList';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Selector } from '@astryxdesign/core/Selector';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Tab, TabList } from '@astryxdesign/core/TabList';
import { proportional, Table } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation } from '@tanstack/react-query';
import { useId, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { isAllowedIn } from '../../api/session';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { PAGE_SIZE, useAddressFilter } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { useSignedIn } from '../../shell/useSignedIn';
import { newRequestAddress } from '../requests/requests';
import { newWorkOrderAddress } from '../workOrders/workOrders';
import { AssetFiles } from './AssetFiles';
import { AssetTable } from './AssetList';
import { Waiting } from './Waiting';
import {
  assetAddress, copyAddress, editAddress, labelAddress, oneOf, partAddress, placeName, STATUSES, useAsset, useAssetHistory, useOrgId, useParts, useRefreshAssets,
  type AssetDetails,
} from './assets';
import { useWriteValue } from './useWriteValue';

type Value = components['schemas']['AssetAttributeItem'];
type HistoryItem = components['schemas']['AssetHistoryItem'];

const TABS = ['technical', 'service', 'parts', 'files', 'history'] as const;
const ACTIONS = {
  'asset.created': 'created', 'asset.updated': 'updated', 'asset.status_changed': 'statusChanged', 'asset.deactivated': 'deactivated',
  'asset.file_added': 'fileAdded', 'asset.file_deleted': 'fileDeleted',
  'asset.label_created': 'labelCreated', 'asset.label_revoked': 'labelRevoked',
  'asset.work_closed': 'workClosed', 'asset.work_reopened': 'workReopened',
} as const;
const isKnown = (action: string): action is keyof typeof ACTIONS => action in ACTIONS;

const CELL_WIDTH = 160;

function Values({ values }: { values: Value[] }) {
  const write = useWriteValue();
  return (
    <MetadataList>
      {values.map((value) => <MetadataListItem key={value.definitionId} label={value.label}>{write(value)}</MetadataListItem>)}
    </MetadataList>
  );
}

function Status({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const refresh = useRefreshAssets();
  const path = { orgId: useOrgId(), id: asset.id };
  const [status, setStatus] = useState(asset.operatingStatus);
  const save = useMutation({
    mutationFn: () => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/operating-status', { params: { path }, body: { version: asset.version, status } })),
    onSettled: refresh,
  });
  return (
    <>
      <ProblemBanner error={save.error} />
      <Selector
        label={t('assets.operatingStatus')}
        value={status}
        options={STATUSES.map((value) => ({ value, label: t(`assets.${value}`) }))}
        onChange={(value) => setStatus(oneOf(STATUSES, value) ?? status)}
        isDisabled={!asset.isActive}
      />
      <HStack>
        <Button label={t('assets.saveStatus')} isDisabled={!asset.isActive} isLoading={save.isPending} onClick={() => save.mutate()} />
      </HStack>
    </>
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
      {active !== undefined && active > 0 && <Text color="secondary">{t('assets.partsFirst', { count: active })}</Text>}
      {active === 0 && <HStack><ConfirmButton label={t('assets.deactivate')} question={t('assets.question')} onConfirm={deactivate} /></HStack>}
    </>
  );
}

function Technical({ asset, canManage }: { asset: AssetDetails; canManage: boolean }) {
  const { t } = useTranslation();
  const { brand, model, serialNumber, attributes, otherAttributes, isActive } = asset;
  return (
    <VStack gap={6}>
      <SettingsGroup title={t('assets.technical')}>
        <MetadataList>
          <MetadataListItem label={t('assets.brand')}>{brand ?? '–'}</MetadataListItem>
          <MetadataListItem label={t('assets.model')}>{model ?? '–'}</MetadataListItem>
          <MetadataListItem label={t('assets.serialNumber')}>{serialNumber ?? '–'}</MetadataListItem>
        </MetadataList>
        {attributes.length > 0 && <Values values={attributes} />}
      </SettingsGroup>
      {otherAttributes.length > 0 && (
        <SettingsGroup title={t('assets.otherValues')} help={t('assets.otherValuesHelp')}><Values values={otherAttributes} /></SettingsGroup>
      )}
      {canManage && (
        <SettingsGroup title={t('assets.operation')} help={t(isActive ? 'assets.operationHelp' : 'assets.inactiveHelp')}>
          <Status key={asset.version} asset={asset} />
          {isActive && <Deactivate asset={asset} />}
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
        <MetadataList>
          <MetadataListItem label={t('assets.installedOn')}>{write(asset.installedOn)}</MetadataListItem>
          <MetadataListItem label={t('assets.warrantyStartsOn')}>{write(asset.warrantyStartsOn)}</MetadataListItem>
          <MetadataListItem label={t('assets.warrantyEndsOn')}>{write(asset.warrantyEndsOn)}</MetadataListItem>
        </MetadataList>
      </SettingsGroup>
      <SettingsGroup title={t('assets.people')} help={t('assets.peopleHelp')}>
        <MetadataList>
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
  const { dateTime } = useDates();
  const { page, change } = useAddressFilter();
  const { data, error } = useAssetHistory(id, page);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <Table<HistoryItem & Record<string, unknown>>
          aria-label={t('assets.history')}
          data={data.items}
          idKey="id"
          columns={[
            {
              key: 'action',
              header: t('assets.change'),
              width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ action }) => <Text>{t(`assets.${isKnown(action) ? ACTIONS[action] : 'updated'}`)}</Text>,
            },
            {
              key: 'actorName',
              header: t('members.person'),
              width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ actorName }) => <Text>{actorName ?? '–'}</Text>,
            },
            {
              key: 'occurredAt',
              header: t('assets.when'),
              width: proportional(1, { minWidth: CELL_WIDTH }),
              renderCell: ({ occurredAt }) => <Text>{dateTime(occurredAt)}</Text>,
            },
          ]}
        />
      )}
      {data && data.total > PAGE_SIZE && (
        <Pagination page={page} onChange={(next) => change('page', String(next))} totalItems={data.total} pageSize={PAGE_SIZE} />
      )}
    </VStack>
  );
}

function OneAsset({ asset }: { asset: AssetDetails }) {
  const { t } = useTranslation();
  const account = useSignedIn();
  const panelId = useId();
  const address = useAddressFilter();
  const tab = oneOf(TABS, address.text('tab')) ?? 'technical';
  const canManage = isAllowedIn(account, 'ManageAssets', asset.facilityId);
  const { id, code, name, path, parent, categoryName, criticality, operatingStatus, isActive } = asset;
  return (
    <Page
      title={name}
      actions={(
        <>
          {canManage && <Button label={t('departments.edit')} href={editAddress(id)} />}
          {canManage && <Button label={t('assets.copy')} href={copyAddress(id)} />}
          <Button label={t('labels.label')} href={labelAddress(id)} />
          {isActive && isAllowedIn(account, 'CreateRequests', asset.facilityId) && (
            <Button label={t('requests.report')} href={newRequestAddress(id)} />
          )}
          {isActive && isAllowedIn(account, 'ManageWorkOrders', asset.facilityId) && (
            <Button label={t('workOrders.new')} href={newWorkOrderAddress(id)} />
          )}
          <Link href="/assets">{t('assets.all')}</Link>
        </>
      )}
    >
      <MetadataList>
        <MetadataListItem label={t('locations.code')}>{code}</MetadataListItem>
        <MetadataListItem label={t('assets.place')}>{placeName(path)}</MetadataListItem>
        {parent && <MetadataListItem label={t('assets.parent')}><Link href={assetAddress(parent.id)}>{parent.name}</Link></MetadataListItem>}
        <MetadataListItem label={t('categories.category')}>{categoryName}</MetadataListItem>
        <MetadataListItem label={t('assets.operatingStatus')}>{t(`assets.${operatingStatus}`)}</MetadataListItem>
        <MetadataListItem label={t('assets.criticality')}>{t(`assets.${criticality}`)}</MetadataListItem>
        <MetadataListItem label={t('locations.state')}>
          <Badge variant={isActive ? 'success' : 'neutral'} label={t(isActive ? 'assets.active' : 'assets.inactive')} />
        </MetadataListItem>
      </MetadataList>
      <TabList role="tablist" aria-label={t('assets.sections')} value={tab} onChange={(value) => address.change('tab', value)} hasDivider>
        {TABS.map((value) => <Tab key={value} value={value} label={t(`assets.${value}`)} panelId={panelId} />)}
      </TabList>
      <VStack id={panelId} role="tabpanel" aria-label={t(`assets.${tab}`)}>
        {tab === 'technical' && <Technical asset={asset} canManage={canManage} />}
        {tab === 'service' && <Service asset={asset} />}
        {tab === 'parts' && <Parts asset={asset} canManage={canManage} />}
        {tab === 'files' && <AssetFiles id={id} canManage={canManage} />}
        {tab === 'history' && <History id={id} />}
      </VStack>
    </Page>
  );
}

/** The card of one asset. The open section stands in the address. */
export default function AssetPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  return data ? <OneAsset key={id} asset={data} /> : <Waiting error={error} />;
}
