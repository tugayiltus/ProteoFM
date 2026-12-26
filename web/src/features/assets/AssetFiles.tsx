import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { FileList } from '../files/FileList';
import { fileBody } from '../files/files';
import { useAssetFiles, useOrgId, useRefreshAssets } from './assets';

/** The photos and documents of an asset. */
export function AssetFiles({ id, canManage }: { id: string; canManage: boolean }) {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const refresh = useRefreshAssets();
  const { data, error } = useAssetFiles(id, useAddressFilter().page);
  const send = (file: File) => unwrap(api.POST('/api/v1/orgs/{orgId}/assets/{id}/files', {
    params: { path: { orgId, id }, query: { name: file.name } }, ...fileBody(file),
  }));
  return <FileList label={t('assets.files')} data={data} error={error} canManage={canManage} send={send} refresh={refresh} />;
}
