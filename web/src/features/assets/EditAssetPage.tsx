import { Link } from '@astryxdesign/core/Link';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { api, unwrap } from '../../api/client';
import { Page } from '../../shell/Page';
import type { CategoryItem } from '../categories/categories';
import { useLocationTree, type LocationItem } from '../locations/locations';
import { AssetForm } from './AssetForm';
import { Waiting } from './Waiting';
import { assetAddress, useAsset, useCategory, useOrgId, useRefreshAssets, type AssetDetails, type AssetInput } from './assets';

interface Props { asset: AssetDetails; category: CategoryItem; tree: LocationItem[]; onReload: () => Promise<unknown> }

function EditAsset({ asset, category, tree, onReload }: Props) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const refresh = useRefreshAssets();
  const path = { orgId: useOrgId(), id: asset.id };
  // What the person saw stays the base, also when the asset is read again behind the form.
  const [start] = useState({ asset, category });
  const save = async (input: AssetInput) => {
    const body = { ...input, version: start.asset.version };
    await unwrap(api.PUT('/api/v1/orgs/{orgId}/assets/{id}', { params: { path }, body }));
    await refresh();
    await navigate(assetAddress(asset.id), { replace: true });
  };
  return (
    <Page title={t('departments.editTitle', { name: start.asset.name })} actions={<Link href={assetAddress(asset.id)}>{t('assets.back')}</Link>}>
      <AssetForm start={start.asset} category={start.category} tree={tree} editedId={asset.id} onSave={save} onReload={onReload} />
    </Page>
  );
}

/** Changes the card of an asset. */
export default function EditAssetPage() {
  const { id = '' } = useParams();
  const [round, setRound] = useState(0);
  const asset = useAsset(id);
  const category = useCategory(asset.data?.categoryId ?? null);
  const tree = useLocationTree();
  const reload = async () => {
    // When the reading fails, the entries stay.
    await asset.refetch({ throwOnError: true });
    setRound((count) => count + 1);
  };
  if (!asset.data || !category.data || !tree.data) {
    return <Waiting error={asset.error ?? category.error ?? tree.error} />;
  }

  return <EditAsset key={`${id}/${round}`} asset={asset.data} category={category.data} tree={tree.data} onReload={reload} />;
}
