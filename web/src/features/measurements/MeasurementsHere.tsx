import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import { useAddressFilter } from '../../shell/useAddressFilter';
import { MeasurementTable } from './MeasurementTable';
import { newMeasurementAddress, useMeasurements, type MeasuredPlace } from './measurements';

/** What is measured at one asset or in one location. */
export function MeasurementsHere({ place, canAdd }: { place: MeasuredPlace; canAdd: boolean }) {
  const { t } = useTranslation();
  const address = useAddressFilter();
  const { data, error } = useMeasurements({ ...place, page: address.page });
  return (
    <VStack gap={4}>
      {canAdd && <HStack><Button label={t('measurements.new')} variant="primary" href={newMeasurementAddress(place)} /></HStack>}
      <ListFrame address={address} none={t('measurements.noneHere')} error={error} data={data}>
        <MeasurementTable label={t('nav.measurements')} items={data?.items ?? []} hasPlace={false} />
      </ListFrame>
    </VStack>
  );
}
