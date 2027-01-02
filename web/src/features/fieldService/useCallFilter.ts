import type { useAddressFilter } from '../../shell/useAddressFilter';
import { useDebounced } from '../../shell/useDebounced';
import { oneOf } from '../assets/assets';
import { periodOf } from '../reports/period';
import { PRIORITIES } from '../workCatalog/workCatalog';
import { MEASURES, WORK_STATUSES } from '../workOrders/workOrders';
import { CALL_SOURCES, type CallFilter } from './fieldService';

/** What the address asks of the calls. The list and its file ask the same question. */
export function useCallFilter(address: ReturnType<typeof useAddressFilter>): CallFilter {
  return {
    search: useDebounced(address.search),
    site: address.id('site'),
    source: oneOf(CALL_SOURCES, address.text('source')),
    status: oneOf(WORK_STATUSES, address.text('status')),
    priority: oneOf(PRIORITIES, address.text('priority')),
    team: address.id('team'),
    callerDepartment: address.id('callerDepartment'),
    type: address.id('type'),
    measure: oneOf(MEASURES, address.text('measure')),
    period: periodOf(address.text),
  };
}
