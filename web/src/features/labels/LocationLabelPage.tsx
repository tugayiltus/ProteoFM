import { useParams } from 'react-router';
import { Waiting } from '../assets/Waiting';
import { locationAddress, useLocationDetails, useRefresh } from '../locations/locations';
import { OneLabel } from './OneLabel';

/** The printed code of one location. */
export default function LocationLabelPage() {
  const { id = '' } = useParams();
  const { data, error } = useLocationDetails(id);
  const refresh = useRefresh();
  if (!data) {
    return <Waiting error={error} />;
  }
  const { name, facilityId, isActive } = data;
  return <OneLabel key={id} record={{ kind: 'location', id, name, facilityId, address: locationAddress(id), takesNewLabel: isActive }} refresh={refresh} />;
}
