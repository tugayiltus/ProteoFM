import { useParams } from 'react-router';
import { WaitingForLocation } from '../locations/WaitingForLocation';
import { locationAddress, useLocationDetails, useRefresh } from '../locations/locations';
import { OneLabel } from './OneLabel';

/** The printed code of one location. */
export default function LocationLabelPage() {
  const { id = '' } = useParams();
  const { data, error } = useLocationDetails(id);
  const refresh = useRefresh();
  if (!data) {
    return <WaitingForLocation error={error} />;
  }
  const { name, facilityId, isActive, isSample } = data;
  return <OneLabel key={id} record={{ kind: 'location', id, name, facilityId, isSample, address: locationAddress(id), takesNewLabel: isActive }} refresh={refresh} />;
}
