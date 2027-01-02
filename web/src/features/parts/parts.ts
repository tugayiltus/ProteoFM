import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useTranslation } from 'react-i18next';
import { api, readAll, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { sendOnce } from '../../api/sendOnce';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useOrgId, type Entry } from '../assets/assets';
import { costsRoot } from '../costs/costs';
import { pauseWhileChecked } from '../files/files';
import { workOrderRoot } from '../workOrders/workOrders';

type Schemas = components['schemas'];
export type PartItem = Schemas['PartItem'];
export type PartDetails = Schemas['PartDetails'];
export type PartContent = Schemas['PartContent'];
export type PartUnit = Schemas['PartUnit'];
export type WarehouseItem = Schemas['WarehouseItem'];
export type BinItem = Schemas['BinItem'];
export type StockItem = Schemas['StockItem'];
export type MovementItem = Schemas['StockMovementItem'];
export type ReservationItem = Schemas['ReservationItem'];
export type ProposalItem = Schemas['ProposalItem'];
export type WindowNeed = Schemas['WindowNeed'];
export type SerialUse = Schemas['SerialUseItem'];
export type WorkPartItem = Schemas['WorkPartItem'];
export type ExportFormat = Schemas['ExportFormat'];

export const PART_UNITS = [
  'Piece', 'Pair', 'Set', 'Box', 'Roll', 'Meter', 'SquareMeter', 'Liter', 'Kilogram',
] as const satisfies readonly PartUnit[];
/** Whether the unit has single pieces, which can have a number. */
export const isCounted = (unit: PartUnit) => !['Meter', 'SquareMeter', 'Liter', 'Kilogram'].includes(unit);
export const GROUPINGS = ['Category', 'Supplier', 'Warehouse', 'Bin'] as const satisfies readonly Schemas['PartGrouping'][];
export const MOVEMENT_KINDS = [
  'Receipt', 'Issue', 'Return', 'TransferOut', 'TransferIn', 'Count', 'SupplierReturn', 'Reversal',
] as const satisfies readonly Schemas['StockMovementKind'][];
export const PROPOSAL_STATES = ['Open', 'Accepted', 'Dismissed'] as const satisfies readonly Schemas['ProposalState'][];
export const EXPORT_FORMATS = ['Csv', 'Xlsx'] as const satisfies readonly ExportFormat[];

export const PARTS_ADDRESS = '/parts';
export const NEW_PART_ADDRESS = `${PARTS_ADDRESS}/new`;
export const partAddress = (id: string) => `${PARTS_ADDRESS}/${id}`;
export const editPartAddress = (id: string) => `${partAddress(id)}/edit`;
export const partsOfAssetAddress = (assetId: string) => `${PARTS_ADDRESS}?asset=${assetId}`;
export const QUICK_PARTS_ADDRESS = '/quick-parts';
export const WAREHOUSES_ADDRESS = '/warehouses';
export const warehouseAddress = (id: string) => `${WAREHOUSES_ADDRESS}/${id}`;
export const PROPOSALS_ADDRESS = '/stock/proposals';
export const proposalAddress = (id: string) => `${PROPOSALS_ADDRESS}/${id}`;
export const SLOW_ADDRESS = '/stock/slow';
export const WINDOW_NEEDS_ADDRESS = '/stock/window-needs';

/** Two parts can have the same name. The SKU is there once only, so it always stands with the name. */
export const partLabel = ({ sku, name }: { sku: string; name: string }) => `${sku} · ${name}`;
export const binLabel = ({ warehouseName, binCode }: { warehouseName: string; binCode: string }) => `${warehouseName} · ${binCode}`;
export const warehouseOption = ({ id, code, name, facilityName }: WarehouseItem) => ({ value: id, label: `${code} · ${name}, ${facilityName}` });
/** What nobody has reserved. */
export const freeOf = ({ onHand, reserved }: { onHand: number; reserved: number }) => onHand - reserved;

/** Nobody has to order yet when an order is on its way, but whoever needs the part now should know. */
export const isLow = (part: Pick<PartItem, 'isActive' | 'onHand' | 'reserved' | 'reorderPoint'>) => (
  part.isActive && part.reorderPoint !== null && freeOf(part) <= part.reorderPoint
);

/** What was issued and has not come back yet. */
export const outstandingOf = ({ quantity, returned }: MovementItem) => -quantity - returned;

/** A part in a choice, with the unit that its quantities have. */
export interface PartEntry extends Entry { unit: PartUnit }
export const partEntry = ({ id, sku, name, unit }: { id: string; sku: string; name: string; unit: PartUnit }): PartEntry => (
  { id, label: partLabel({ sku, name }), unit }
);

/** Leaves out what nobody has chosen. */
const given = <T extends object>(filter: T) => (
  Object.fromEntries(Object.entries(filter).filter(([, value]) => value !== null && value !== '')) as { [K in keyof T]?: NonNullable<T[K]> }
);

const root = (orgId: string) => ['orgs', orgId, 'stock'] as const;
export { root as stockRoot };
export const workPartsKey = (orgId: string) => [...workOrderRoot(orgId), 'parts'] as const;

/** Reads the parts, the stores and the stock again, also those on the page of a work order, and the costs that follow them. */
export function useRefreshStock() {
  const orgId = useOrgId();
  const client = useQueryClient();
  return async () => {
    await Promise.all([root(orgId), workPartsKey(orgId), costsRoot(orgId)].map((queryKey) => client.invalidateQueries({ queryKey })));
  };
}

export interface PartFilter {
  search: string; category: string | null; supplier: string | null; warehouseId: string | null; binId: string | null; assetId: string | null;
  isActive: boolean | null;
}

export function useParts(filter: PartFilter, page: number, isShown: boolean) {
  const orgId = useOrgId();
  const query = { ...given({ ...filter, search: filter.search.trim() }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'parts', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/parts', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
    enabled: isShown,
  });
}

export function usePartGroups(by: Schemas['PartGrouping'], filter: PartFilter, page: number, isShown: boolean) {
  const orgId = useOrgId();
  const query = { ...given({ ...filter, search: filter.search.trim() }), by, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'groups', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/parts/groups', { params: { path: { orgId }, query }, signal })),
    enabled: isShown,
  });
}

export function usePart(id: string | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'part', id],
    enabled: id !== null,
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/parts/{id}', { params: { path: { orgId, id: id ?? '' } } })),
  });
}

export function usePartFiles(id: string, page: number) {
  const orgId = useOrgId();
  const query = { page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'files', id, page],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/parts/{id}/files', { params: { path: { orgId, id }, query } })),
    placeholderData: (previous) => previous,
    refetchInterval: ({ state }) => pauseWhileChecked(state.data?.items.map(({ scanState }) => scanState)),
  });
}

/** Finds the part with this SKU, barcode or code of a supplier. It only reads: a scan never moves stock. */
export function useFindPart() {
  const orgId = useOrgId();
  return (code: string) => unwrap(api.GET('/api/v1/orgs/{orgId}/parts/lookup', { params: { path: { orgId }, query: { code } } }));
}

export function useWarehouses(facilityId: string | null, isActive: boolean | null, page: number) {
  const orgId = useOrgId();
  const query = { ...given({ facilityId, isActive }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'warehouses', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/warehouses', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** Every store that the person sees, for a choice or to find one of them. */
export function useAllWarehouses() {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'all warehouses'],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/warehouses', { params: { path: { orgId }, query }, signal }))
    )),
  });
}

/** Every bin of one store. */
export function useBins(warehouseId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'bins', warehouseId],
    queryFn: ({ signal }) => readAll((query) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/warehouses/{id}/bins', { params: { path: { orgId, id: warehouseId }, query }, signal }))
    )),
    enabled: warehouseId !== '',
  });
}

/** What a list of the stock is about: one part, one store or one site. */
export interface StockPlace { partId?: string; warehouseId?: string; facilityId?: string }

export function useStock(place: StockPlace, page: number) {
  const orgId = useOrgId();
  const query = { ...place, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'lines', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** Every bin of the site that has this part, for a choice. */
export function useStockOf(partId: string, facilityId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'all lines', partId, facilityId],
    queryFn: ({ signal }) => readAll((page) => (
      unwrap(api.GET('/api/v1/orgs/{orgId}/stock', { params: { path: { orgId }, query: { partId, facilityId, ...page } }, signal }))
    )),
  });
}

type MovementFilter = StockPlace & { workOrderId?: string; kind?: Schemas['StockMovementKind'] };

export function useMovements(filter: MovementFilter, page: number, isShown = true) {
  const orgId = useOrgId();
  const query = { ...filter, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'movements', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/movements', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
    enabled: isShown,
  });
}

/** What the open work of a window needs together. The window is given as two instants, and the second one is outside of it. */
export function useWindowNeeds(window: { facilityId: string; from: string; until: string; assetId: string | null } | null) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'window needs', window],
    enabled: window !== null,
    queryFn: ({ signal }) => {
      const { facilityId = '', from = '', until = '', assetId = null } = window ?? {};
      const query = { facilityId, from, until, ...(assetId && { assetId }) };
      return unwrap(api.GET('/api/v1/orgs/{orgId}/stock/window-needs', { params: { path: { orgId }, query }, signal }));
    },
  });
}

/** The numbered pieces that work took. A number is found only as a whole. */
export function useSerials(filter: { partId: string; serial?: string; isOut: boolean | null }, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'serials', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/serials', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** Every numbered piece of this issue that has not come back. */
export function useSerialsOut({ id, partId, workOrderId }: MovementItem) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'serials out', id],
    queryFn: async ({ signal }) => {
      const found = await readAll((page) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/serials', {
        params: { path: { orgId }, query: { partId, ...(workOrderId && { workOrderId }), isOut: true, ...page } }, signal,
      })));
      return found.filter(({ issueId }) => issueId === id).map(({ serial }) => serial);
    },
  });
}

/** What work still holds in one store. */
export function useReservations(warehouseId: string, page: number) {
  const orgId = useOrgId();
  const query = { warehouseId, isOpen: true, page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'reservations', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/reservations', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

/** The short list of each store that came from the price lists of outside systems. It names no prices. */
export function useQuickParts(filter: { warehouseId: string | null; assetId: string | null; search: string }, page: number) {
  const orgId = useOrgId();
  const { search, ...ids } = filter;
  const query = { ...given({ ...ids, search: search || null }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'quick', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/quick-parts', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useSlowParts(days: number | null, filter: { facilityId: string | null; warehouseId: string | null }, page: number) {
  const orgId = useOrgId();
  const query = { ...given({ ...filter, days }), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'slow', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/slow', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useProposals(filter: { state: Schemas['ProposalState'] | null; warehouseId: string | null }, page: number) {
  const orgId = useOrgId();
  const query = { ...given(filter), page, pageSize: PAGE_SIZE };
  return useQuery({
    queryKey: [...root(orgId), 'proposals', query],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/proposals', { params: { path: { orgId }, query }, signal })),
    placeholderData: (previous) => previous,
  });
}

export function useProposal(id: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...root(orgId), 'proposal', id],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/stock/proposals/{id}', { params: { path: { orgId, id } } })),
  });
}

/** What a work order needs, holds and has used. */
export function useWorkParts(workOrderId: string) {
  const orgId = useOrgId();
  return useQuery({
    queryKey: [...workPartsKey(orgId), workOrderId],
    queryFn: () => unwrap(api.GET('/api/v1/orgs/{orgId}/work-orders/{id}/parts', { params: { path: { orgId, id: workOrderId } } })),
  });
}

/** Gets the stock or its ledger as a file in the language of the interface and hands it to the browser. */
export function useStockExport(what: 'stock' | 'movements', place: MovementFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  return useMutation({
    mutationFn: async (format: ExportFormat) => {
      const options = { params: { path: { orgId }, query: { ...place, format, language: i18n.language } }, parseAs: 'blob' as const };
      const call = what === 'stock'
        ? api.GET('/api/v1/orgs/{orgId}/stock/export', options)
        : api.GET('/api/v1/orgs/{orgId}/stock/movements/export', options);
      const file = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `${what}.${format.toLowerCase()}`);
      saveFile(file, name);
      return name;
    },
  });
}

/**
 * The changes of the stock. Each one counts once, also when it is sent again after a lost connection.
 * No page changes a quantity by itself: after every answer, also after a refusal, the quantities are read again.
 */
export function useStockChanges() {
  const orgId = useOrgId();
  const refresh = useRefreshStock();
  const path = { orgId };
  const send = async (what: string, body: object, request: (headers: Record<string, string>) => Promise<unknown>) => {
    try {
      await sendOnce(['stock', orgId, what, body], request);
    } catch (error) {
      void refresh();
      throw error;
    }

    await refresh();
  };
  return {
    refresh,
    addSource: (body: Schemas['NewStockSource']) => send('add source', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock-sources', { params: { path }, headers, body }))
    )),
    removeSource: (id: string) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/stock-sources/{id}', { params: { path: { ...path, id } } })).finally(refresh)
    ),
    reconcile: (id: string, body: Schemas['StockReconciliation']) => send(`reconcile ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock-sources/{id}/reconciliations', { params: { path: { ...path, id } }, headers, body }))
    )),
    receive: (body: Schemas['StockReceipt']) => send('receive', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/receive', { params: { path }, headers, body }))
    )),
    transfer: (body: Schemas['StockTransfer']) => send('transfer', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/transfer', { params: { path }, headers, body }))
    )),
    count: (body: Schemas['StockCount']) => send('count', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/count', { params: { path }, headers, body }))
    )),
    issue: (body: Schemas['StockIssue']) => send('issue', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/issue', { params: { path }, headers, body }))
    )),
    giveBack: (body: Schemas['StockReturn']) => send('return', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/return', { params: { path }, headers, body }))
    )),
    reserve: (body: Schemas['NewReservation']) => send('reserve', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/reserve', { params: { path }, headers, body }))
    )),
    release: (id: string) => send('release', { id }, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/reservations/{id}/release', { params: { path: { ...path, id } }, headers }))
    )),
    need: (workOrderId: string, partId: string, body: Schemas['PartNeedChange']) => send(`need ${workOrderId} ${partId}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/work-orders/{id}/parts/{partId}', {
        params: { path: { ...path, id: workOrderId, partId } }, headers, body,
      }))
    )),
    accept: (id: string, body: Schemas['ProposalAcceptance']) => send(`accept ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/proposals/{id}/accept', { params: { path: { ...path, id } }, headers, body }))
    )),
    dismiss: (id: string, body: Schemas['ProposalDismissal']) => send(`dismiss ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/stock/proposals/{id}/dismiss', { params: { path: { ...path, id } }, headers, body }))
    )),
    changePart: (id: string, body: Schemas['PartChange']) => send(`part ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/parts/{id}', { params: { path: { ...path, id } }, headers, body }))
    )),
    addEquivalent: (id: string, body: Schemas['NewEquivalent']) => send(`equivalent ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/parts/{id}/equivalents', { params: { path: { ...path, id } }, headers, body }))
    )),
    removeEquivalent: (id: string, equivalentId: string) => send(`no equivalent ${id}`, { equivalentId }, (headers) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/parts/{id}/equivalents/{equivalentId}', {
        params: { path: { ...path, id, equivalentId } }, headers,
      }))
    )),
    addAsset: (id: string, body: Schemas['NewPartAsset']) => send(`asset ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/parts/{id}/assets', { params: { path: { ...path, id } }, headers, body }))
    )),
    removeAsset: (id: string, assetId: string) => send(`no asset ${id}`, { assetId }, (headers) => (
      unwrap(api.DELETE('/api/v1/orgs/{orgId}/parts/{id}/assets/{assetId}', { params: { path: { ...path, id, assetId } }, headers }))
    )),
    addWarehouse: (body: Schemas['NewWarehouse']) => send('warehouse', body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/warehouses', { params: { path }, headers, body }))
    )),
    changeWarehouse: (id: string, body: Schemas['WarehouseChange']) => send(`warehouse ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/warehouses/{id}', { params: { path: { ...path, id } }, headers, body }))
    )),
    addBin: (id: string, body: Schemas['NewBin']) => send(`bin ${id}`, body, (headers) => (
      unwrap(api.POST('/api/v1/orgs/{orgId}/warehouses/{id}/bins', { params: { path: { ...path, id } }, headers, body }))
    )),
    changeBin: ({ warehouseId, id }: BinItem, body: Schemas['BinChange']) => send(`bin ${id}`, body, (headers) => (
      unwrap(api.PUT('/api/v1/orgs/{orgId}/warehouses/{id}/bins/{binId}', {
        params: { path: { ...path, id: warehouseId, binId: id } }, headers, body,
      }))
    )),
  };
}
