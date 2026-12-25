import { Link } from '@astryxdesign/core/Link';
import { useTranslation } from 'react-i18next';
import { useNavigate, useSearchParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { isAllowedIn } from '../../api/session';
import { Page } from '../../shell/Page';
import { useSignedIn } from '../../shell/useSignedIn';
import { useLocationTree } from '../locations/locations';
import { AssetForm, type AssetStart } from './AssetForm';
import { Waiting } from './Waiting';
import { assetAddress, useAsset, useCategory, useOrgId, useRefreshAssets, type AssetInput } from './assets';

const EMPTY: AssetStart = {
  code: '', name: '', categoryId: '', brand: null, model: null, serialNumber: null, facilityId: '', locationId: null, parent: null,
  criticality: 'Medium', installedOn: null, warrantyStartsOn: null, warrantyEndsOn: null, departmentId: null, departmentName: null,
  responsible: null, maintainer: null, inspector: null, attributes: [], otherAttributes: [],
};

/** A new asset: empty, as a copy of another one, or as a part of another one. */
export default function NewAssetPage() {
  const { t } = useTranslation();
  const account = useSignedIn();
  const navigate = useNavigate();
  const refresh = useRefreshAssets();
  const orgId = useOrgId();
  const [address] = useSearchParams();
  const copyOf = address.get('copyOf');
  const parentId = address.get('parent');
  const original = useAsset(copyOf);
  const parent = useAsset(parentId);
  const category = useCategory(original.data?.categoryId ?? null);
  const tree = useLocationTree();
  const isReady = tree.data && (!copyOf || (original.data && category.data)) && (!parentId || parent.data);
  if (!isReady) {
    return <Waiting error={tree.error ?? original.error ?? category.error ?? parent.error} />;
  }

  const own = tree.data.filter(({ id, kind, isActive }) => kind === 'Facility' && isActive && isAllowedIn(account, 'ManageAssets', id));
  const start: AssetStart = original.data
    // Code and serial number belong to one asset only.
    ? { ...original.data, code: '', serialNumber: null, otherAttributes: [] }
    : {
      ...EMPTY,
      facilityId: parent.data?.facilityId ?? (own.length === 1 ? own[0]?.id : undefined) ?? '',
      locationId: parent.data?.locationId ?? null,
      parent: parent.data ?? null,
    };
  const create = async (input: AssetInput, facilityId: string) => {
    const { id } = await unwrap(api.POST('/api/v1/orgs/{orgId}/assets', { params: { path: { orgId } }, body: { ...input, facilityId, copyOf } }));
    await refresh();
    await navigate(assetAddress(id), { replace: true });
  };
  return (
    <Page
      title={original.data ? t('assets.copyTitle', { name: original.data.name }) : t('assets.newTitle')}
      actions={<Link href="/assets">{t('assets.all')}</Link>}
    >
      <AssetForm key={`${copyOf ?? ''}/${parentId ?? ''}`} start={start} category={category.data ?? null} tree={tree.data} onSave={create} />
    </Page>
  );
}
