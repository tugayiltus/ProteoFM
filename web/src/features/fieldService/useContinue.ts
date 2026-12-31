import { useMutation } from '@tanstack/react-query';
import { api, unwrap } from '../../api/client';
import { useOrgId } from '../assets/assets';
import { useSendWork } from '../workOrders/fulfilment';
import type { WorkOrderDetails } from '../workOrders/workOrders';

/** Lets paused work go on. It starts no timer: whoever does the work starts it. */
export function useContinue({ id, version }: Pick<WorkOrderDetails, 'id' | 'version'>, onDone: () => void) {
  const orgId = useOrgId();
  const send = useSendWork();
  return useMutation({
    mutationFn: () => {
      const body = { version };
      return send([orgId, id, 'call-continue', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/service-calls/{id}/continue', { params: { path: { orgId, id } }, body, headers }))
      ));
    },
    onSuccess: onDone,
  });
}
