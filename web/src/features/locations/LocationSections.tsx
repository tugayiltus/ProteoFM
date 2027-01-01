import { Badge } from '@astryxdesign/core/Badge';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { ChangeHistory } from '../../shell/ChangeHistory';
import { ListFrame } from '../../shell/ListFrame';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { SampleMark } from '../../shell/SampleMark';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { AssetTable } from '../assets/AssetList';
import { useAssetsAt } from '../assets/assets';
import { FileList } from '../files/FileList';
import { fileBody } from '../files/files';
import { WorkOrderTable } from '../workOrders/WorkOrderTable';
import {
  locationAction, locationAddress, useLocationFiles, useLocationHistory, useLocationTree, useLocationWork, useOrgId, useRefresh, type LocationItem,
} from './locations';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const NAME_WIDTH = 200;
const SHORT_WIDTH = 120;

/** The locations directly below this one. */
export function Below({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useLocationTree();
  const items = data?.filter(({ parentId }) => parentId === id);
  return (
    <VStack gap={4}>
      <ProblemBanner error={error} />
      {!items && !error && <Spinner label={t('common.loading')} />}
      {items?.length === 0 && <EmptyState title={t('locations.noneBelow')} />}
      {items && items.length > 0 && (
        <RecordTable<LocationItem & Record<string, unknown>>
          aria-label={t('locations.below')}
          idKey="id"
          data={items}
          columns={[
            {
              key: 'name', header: t('locations.name'), width: proportional(2, { minWidth: NAME_WIDTH }),
              renderCell: ({ id: own, name, isActive, isSample }) => (
                <VStack gap={0}>
                  <Link href={locationAddress(own)}>{name}</Link>
                  {(isSample || !isActive) && (
                    <HStack gap={1} wrap="wrap">
                      {isSample && <SampleMark />}
                      {!isActive && <Badge label={t('locations.inactive')} />}
                    </HStack>
                  )}
                </VStack>
              ),
            },
            { key: 'code', header: t('locations.code'), width: proportional(1, { minWidth: SHORT_WIDTH }) },
            {
              key: 'kind', header: t('locations.kind'), width: proportional(1, { minWidth: SHORT_WIDTH }),
              renderCell: ({ kind }) => <Text>{t(`locations.${kind}`)}</Text>,
            },
          ]}
        />
      )}
    </VStack>
  );
}

export function AssetsHere({ id }: { id: string }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { data, error } = useAssetsAt(id, address.page);
  return (
    <ListFrame address={address} none={t('locations.noAssets')} error={error} data={data}>
      <AssetTable label={t('locations.assets')} items={data?.items ?? []} />
    </ListFrame>
  );
}

/** What is still to do here and below, or what has ended. */
export function WorkHere({ id, isOpen }: { id: string; isOpen: boolean }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { data, error } = useLocationWork(id, isOpen, address.page);
  return (
    <VStack gap={4}>
      <Text type="supporting" color="secondary">{t('locations.workHelp')}</Text>
      <ListFrame address={address} none={t(isOpen ? 'locations.noOpenWork' : 'locations.noPastWork')} error={error} data={data}>
        <WorkOrderTable label={t(isOpen ? 'locations.openWork' : 'locations.pastWork')} items={data?.items ?? []} />
      </ListFrame>
    </VStack>
  );
}

export function LocationFiles({ id, canManage }: { id: string; canManage: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefresh();
  const { data, error } = useLocationFiles(id, useAddressFilter().page);
  const send = (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/locations/{id}/files', {
    params: { path: { orgId, id }, query: { name: file.name } }, ...fileBody(file),
  }));
  return <FileList label={t('locations.files')} data={data} error={error} canManage={canManage} send={send} refresh={refresh} />;
}

/** What happened to the location itself. Its past work has its own section. */
export function History({ id }: { id: string }) {
  const { t } = useTranslation();
  const { data, error } = useLocationHistory(id, useAddressFilter().page);
  return <ChangeHistory label={t('locations.history')} data={data} error={error} textOf={(action) => t(locationAction(action))} />;
}
