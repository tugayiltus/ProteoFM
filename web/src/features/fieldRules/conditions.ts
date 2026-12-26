import { useQuery } from '@tanstack/react-query';
import { api, ApiError, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { useOrgId } from '../assets/assets';
import { fileBody } from '../files/files';
import { useSendWork } from '../workOrders/fulfilment';
import { workOrderRoot, type WorkOrderDetails, type WorkOrderStatus } from '../workOrders/workOrders';
import { STAGES, type FieldConditionKind, type FieldStage } from './fieldRules';
import { measurePosition } from './position';

export type FieldConditionItem = components['schemas']['FieldConditionItem'];
type NewFieldProof = components['schemas']['NewFieldProof'];

/** What the refusal of a picture from the gallery is called. */
export const NO_LIVE_PICTURE = 'field_rule.live_picture_required';

/** The stages whose conditions can be fulfilled now. The server refuses the others. */
const OPEN_STAGES: Partial<Record<WorkOrderStatus, readonly FieldStage[]>> = {
  Assigned: ['Start'], Viewed: ['Start'], InProgress: ['Step', 'HandIn'],
};
const BEFORE_START: readonly WorkOrderStatus[] = ['PendingApproval', 'Open', 'Assigned', 'Viewed'];
const ENDED: readonly WorkOrderStatus[] = ['PendingReview', 'Closed', 'Rejected', 'Cancelled'];

export const canFulfil = ({ canWork, status }: WorkOrderDetails, stage: FieldStage) => canWork && (OPEN_STAGES[status]?.includes(stage) ?? false);

/** Whether nothing is asked for any more. What was recorded is still shown. */
export const isOver = ({ status }: WorkOrderDetails) => ENDED.includes(status);

/** The stages that still lie ahead. What the start asked for says nothing any more after it: a place counts only for some minutes. */
export const stagesAhead = ({ status }: WorkOrderDetails) => STAGES.filter((stage) => stage !== 'Create' && (stage !== 'Start' || BEFORE_START.includes(status)));

/** What can be recorded again after it was accepted: a place counts for some minutes only, and a value can be typed wrong. */
export const REPEATABLE: readonly FieldConditionKind[] = ['Place', 'FinalMeasurement'];

/** A confirmed place runs out after some minutes, and the page must not go on showing it as met. */
const PLACE_PAUSE = 60_000;

/** What the published rules of the work ask for, and how it stands for the assigned person. */
export function useFieldConditions(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workOrderRoot(orgId), 'conditions', id],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/field-conditions', { params: { path: { orgId, id } }, signal })),
    refetchInterval: ({ state }) => (state.data?.some(({ kind, isMet, isReleased }) => kind === 'Place' && isMet && !isReleased) ? PLACE_PAUSE : false),
  });
}

/** Records one condition for the person who has the work. */
export function useRecordCondition(id: string, conditionId: string) {
  const orgId = useOrgId();
  const send = useSendWork();
  const path = { orgId, id, conditionId };
  return {
    prove: (body: NewFieldProof) => send([orgId, id, conditionId, 'proof', body], (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/field-conditions/{conditionId}/proof', { params: { path }, body, headers }))
    )),
    /** Asks the device for its place now and sends it at once. Nothing is measured before or after. */
    checkPlace: async () => {
      const body = await measurePosition();
      await send([orgId, id, conditionId, 'position', body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/field-conditions/{conditionId}/position', { params: { path }, body, headers }))
      ));
    },
  };
}

const named = new WeakMap<File, File>();

/** The file with a name that no other file of the work has. A file whose answer was lost is found again with it, and keeps it. */
export function withOwnName(file: File): File {
  const own = named.get(file) ?? new File([file], `${new Date().toISOString().replaceAll(/\D/g, '')}-${file.name}`, { type: file.type });
  named.set(file, own);
  return own;
}

const NOT_FOUND = 404;
/** The files that have arrived, for a second try after the condition itself was not saved. */
const arrived = new WeakMap<File, string>();

/** Adds a file to the work and tells its id, which the proof of a condition names. */
export function useUploadForProof(id: string) {
  const orgId = useOrgId();
  const send = useSendWork();
  return async (file: File): Promise<string> => {
    const earlier = arrived.get(file);
    if (earlier) {
      return earlier;
    }

    let fileId: string | undefined;
    await send([orgId, id, 'file', file.name, file.type, file.size], async (key) => {
      const { headers, ...body } = fileBody(file);
      const saved = await unwrap(api.POST('/api/v1/orgs/{orgId}/work-orders/{id}/files', {
        params: { path: { orgId, id }, query: { name: file.name } }, ...body, headers: { ...headers, ...key },
      }));
      fileId = saved.id;
    });
    if (!fileId) {
      // The first try had arrived, and only its answer was lost. The list of the files knows the id.
      const files = await readAll((query) => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/files', { params: { path: { orgId, id }, query } })));
      fileId = files.find(({ name }) => name === file.name)?.id;
    }

    if (!fileId) {
      throw new ApiError(NOT_FOUND, 'file.not_found');
    }

    arrived.set(file, fileId);
    return fileId;
  };
}
