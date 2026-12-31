import { hashKey, useMutation, useQuery } from '@tanstack/react-query';
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import type { components } from '../../api/schema';
import { fileNameOf } from '../../shell/fileName';
import { saveFile } from '../../shell/saveFile';
import { PAGE_SIZE, type useAddressFilter } from '../../shell/useAddressFilter';
import { assetAddress, oneOf, useOrgId } from '../assets/assets';
import { certificateAddress, controlAddress } from '../controls/controls';
import { findingAddress } from '../findings/findings';
import { inspectionAddress } from '../inspections/inspections';
import { roundAddress } from '../inspections/rounds';
import { planAddress } from '../maintenance/maintenance';
import { meterAddress } from '../meters/meters';
import { partAddress } from '../parts/parts';
import { orderAddress } from '../purchasing/purchasing';
import { periodOf } from '../reports/period';
import { vendorAddress } from '../vendors/vendors';
import { workOrderAddress } from '../workOrders/workOrders';
import { catalogueRoot, reportAddress, type ReportItem } from './catalogue';

export type ReportFormat = components['schemas']['ReportFormat'];
export type ReportDimension = components['schemas']['ReportDimension'];
export type ReportFigure = components['schemas']['ReportFigure'];
export type ReportFilter = components['schemas']['ReportFilter'];
export type ReportResult = components['schemas']['ReportResult'];
export type ReportRow = components['schemas']['ReportRow'];
export type ReportMeasure = components['schemas']['CardMeasure'];
export type ReportSlice = components['schemas']['ReportSlice'];
export type ReportSubject = components['schemas']['ReportSubject'];
export type ReportUnit = components['schemas']['ReportUnit'];

export const REPORT_FORMATS = ['Csv', 'Xlsx', 'Pdf'] as const satisfies readonly ReportFormat[];

/** Which number of a figure is meant. */
export const MEASURES: Readonly<Record<ReportMeasure, (figure: ReportFigure) => number | null>> = {
  Value: ({ value }) => value,
  Numerator: ({ numerator }) => numerator,
  Denominator: ({ denominator }) => denominator,
  Rows: ({ rows }) => rows,
};

type Address = ReturnType<typeof useAddressFilter>;
type Offer = Pick<ReportItem, 'time' | 'hasTeam' | 'hasAsset' | 'dimensions'>;

/** Reads the question of an address. What the report does not offer is left out, because the server would refuse it. */
export function questionOf(address: Pick<Address, 'text' | 'id'>, { time, hasTeam, hasAsset }: Offer) {
  const { from, to } = periodOf(address.text);
  return {
    from: time === 'Now' ? null : from,
    to: time === 'Now' ? null : to,
    facilityId: address.id('site'),
    teamId: hasTeam ? address.id('team') : null,
    assetId: hasAsset ? address.id('asset') : null,
  };
}

export const dimensionOf = (address: Pick<Address, 'text'>, { dimensions }: Offer) => oneOf(dimensions, address.text('dimension'));

/** The same filter as the names in an address. */
const addressOf = ({ from, to, facilityId, teamId, assetId }: ReportFilter) => ({ from, to, site: facilityId, team: teamId, asset: assetId });

/** The report with this filter, for a link from a card. */
export function resultAddress(id: string, filter: ReportFilter, dimension: ReportDimension | null = null) {
  const named = Object.entries({ ...addressOf(filter), dimension }).filter((entry): entry is [string, string] => Boolean(entry[1]));
  return named.length > 0 ? `${reportAddress(id)}?${new URLSearchParams(named)}` : reportAddress(id);
}

/** The filter as the server asks for it. */
export const filterQuery = ({ from, to, facilityId, teamId, assetId }: ReportFilter) => ({
  ...(from && { from }), ...(to && { to }), ...(facilityId && { facilityId }), ...(teamId && { teamId }), ...(assetId && { assetId }),
});

/** The figures, the slices and one page of the records of a report. */
export function useReportResult(id: string, filter: ReportFilter, dimension: ReportDimension | null, page: number) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const question = { ...filterQuery(filter), ...(dimension && { dimension }) };
  const allPages = [...catalogueRoot(orgId), 'result', id, i18n.language, question];
  return useQuery({
    queryKey: [...allPages, page],
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/report-catalogue/{reportId}', {
      params: { path: { orgId, reportId: id }, query: { ...question, page, pageSize: PAGE_SIZE } }, signal,
    })),
    // Another page has the same figures. Old figures never stand under another filter.
    placeholderData: (previous, last) => (last && hashKey(last.queryKey.slice(0, -1)) === hashKey(allPages) ? previous : undefined),
  });
}

/** Gets the report with the same filter as a file and hands it to the browser. */
export function useReportFile(id: string, filter: ReportFilter) {
  const orgId = useOrgId();
  const { i18n } = useTranslation();
  const question = filterQuery(filter);
  const file = useMutation({
    mutationFn: async (format: ReportFormat) => {
      const call = api.GET('/api/v1/orgs/{orgId}/report-catalogue/{reportId}/export', {
        params: { path: { orgId, reportId: id }, query: { ...question, format, language: i18n.language } }, parseAs: 'blob',
      });
      const content = await unwrap<Blob>(call);
      const name = fileNameOf((await call).response, `${id}.${format.toLowerCase()}`);
      saveFile(content, name);
      return name;
    },
  });
  // What was said about a file belongs to the filter that it was made with.
  const { reset } = file;
  const asked = hashKey([id, question]);
  useEffect(() => reset(), [asked, reset]);
  return file;
}

/** Where a record of each kind is shown. A person and a budget have no page of their own. */
const RECORD_PAGES: Readonly<Record<ReportSubject, ((id: string) => string) | null>> = {
  WorkOrder: workOrderAddress,
  Person: null,
  MaintenancePlan: planAddress,
  Asset: assetAddress,
  Meter: meterAddress,
  Inspection: inspectionAddress,
  InspectionRound: roundAddress,
  Finding: findingAddress,
  ControlPlan: controlAddress,
  Certificate: certificateAddress,
  Vendor: vendorAddress,
  Part: partAddress,
  PurchaseOrder: orderAddress,
  Budget: null,
};

export const recordAddress = (subject: ReportSubject, id: string) => RECORD_PAGES[subject]?.(id) ?? null;
