import { useParams } from 'react-router';
import { Waiting } from '../assets/Waiting';
import { assetAddress, useAsset, useRefreshAssets } from '../assets/assets';
import { OneLabel } from './OneLabel';

/** The printed code of one asset. */
export default function LabelPage() {
  const { id = '' } = useParams();
  const { data, error } = useAsset(id);
  const refresh = useRefreshAssets();
  if (!data) {
    return <Waiting error={error} />;
  }
  const { name, facilityId, isSample } = data;
  return <OneLabel key={id} record={{ kind: 'asset', id, name, facilityId, isSample, address: assetAddress(id), takesNewLabel: true }} refresh={refresh} />;
}
