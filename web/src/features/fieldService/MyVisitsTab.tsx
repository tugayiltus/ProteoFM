import { SegmentedControl, SegmentedControlItem } from '@astryxdesign/core/SegmentedControl';
import { useTranslation } from 'react-i18next';
import { ListFrame } from '../../shell/ListFrame';
import type { useAddressFilter } from '../../shell/useAddressFilter';
import { oneOf } from '../assets/assets';
import { VisitList } from './VisitList';
import { useMyVisits, VISIT_VIEWS } from './fieldService';

/** The visits of the signed-in person. The list needs neither a place of the device nor a map. */
export function MyVisitsTab({ address }: { address: ReturnType<typeof useAddressFilter> }) {
  const { t } = useTranslation();
  const view = oneOf(VISIT_VIEWS, address.text('view')) ?? 'Open';
  const { data, error } = useMyVisits(view, address.page);
  return (
    <ListFrame
      address={address}
      filters={(
        <SegmentedControl label={t('fieldService.view')} value={view} onChange={(next) => address.change('view', next)}>
          {VISIT_VIEWS.map((one) => <SegmentedControlItem key={one} value={one} label={t(`fieldService.views.${one}`)} />)}
        </SegmentedControl>
      )}
      none={t(`fieldService.noneOf.${view}`)}
      error={error}
      data={data}
    >
      <VisitList label={t('fieldService.tab.mine')} visits={data?.items ?? []} address={address} />
    </ListFrame>
  );
}
