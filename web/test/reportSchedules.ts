import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { SITE } from './locations';
import { ADA, BORA } from './members';
import { NORTH } from './people';
import { COMPLETED_WORK, DUE_CONTROLS } from './reportCatalogue';

export type ReportScheduleItem = components['schemas']['ReportScheduleItem'];
export type ReportRunItem = components['schemas']['ReportRunItem'];

export const SCHEDULES = `/orgs/${NORTH.id}/report-schedules`;
export const RUNS = `/orgs/${NORTH.id}/report-runs`;

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000ec${last}`;

/** Every Monday at seven, by the clock of the site. */
export const WEEKLY_WORK: ReportScheduleItem = {
  id: id('01'), name: 'Work of the week', reportId: COMPLETED_WORK.id, reportName: COMPLETED_WORK.name, facilityId: SITE.id,
  filter: { from: null, to: null, facilityId: SITE.id, teamId: null, assetId: null }, format: 'Pdf', frequency: 'Weekly', day: 1, minute: 420,
  recipients: [{ id: ADA.id, name: ADA.displayName, isEntitled: true }], validUntil: '2027-06-30', state: 'Active', nextRunAt: '2027-01-11T04:00:00Z',
  language: null, version: 3,
};
export const STOPPED_PLAN: ReportScheduleItem = {
  ...WEEKLY_WORK, id: id('02'), name: 'Certificates of the month', reportId: DUE_CONTROLS.id, reportName: DUE_CONTROLS.name, format: 'Xlsx',
  frequency: 'Monthly', day: 5, state: 'Stopped', nextRunAt: null, language: 'de', version: 6,
  recipients: [{ id: ADA.id, name: ADA.displayName, isEntitled: true }, { id: BORA.id, name: BORA.displayName, isEntitled: false }],
};
/** The person who planned it lost the right to the report. */
export const CLOSED_PLAN: ReportScheduleItem = {
  ...WEEKLY_WORK, id: id('03'), name: 'Work of yesterday', frequency: 'Daily', day: null, state: 'OwnerWithoutRight', nextRunAt: null,
};
export const ALL_SCHEDULES = [WEEKLY_WORK, STOPPED_PLAN, CLOSED_PLAN];

export const WAITING_RUN: ReportRunItem = {
  id: id('11'), scheduleId: WEEKLY_WORK.id, name: WEEKLY_WORK.name, reportId: COMPLETED_WORK.id, reportName: COMPLETED_WORK.name, format: 'Pdf',
  periodFrom: '2026-12-28', periodTo: '2027-01-03', state: 'Waiting', attempts: 0, lastError: null, nextTryAt: '2027-01-04T04:00:00Z',
  createdAt: '2027-01-04T04:00:00Z', sentAt: null, expiresAt: null, downloadedAt: null, recipientName: ADA.displayName, isOwn: true, canDownload: false,
  version: 1,
};
export const SENT_RUN: ReportRunItem = {
  ...WAITING_RUN, id: id('12'), name: 'Work of the night', state: 'Sent', attempts: 1, nextTryAt: null, sentAt: '2027-01-04T04:01:00Z',
  expiresAt: '2027-01-11T04:01:00Z', version: 2,
};
export const FAILED_RUN: ReportRunItem = {
  ...WAITING_RUN, id: id('13'), name: 'Work of the west', state: 'Failed', attempts: 5, lastError: 'SmtpProtocolException', nextTryAt: null, version: 7,
};
export const REFUSED_RUN: ReportRunItem = { ...WAITING_RUN, id: id('14'), name: 'Work of the store', state: 'Refused', nextTryAt: null, version: 2 };
export const HOMELESS_RUN: ReportRunItem = { ...FAILED_RUN, id: id('15'), name: 'Work of the roof', attempts: 1, lastError: 'NoAddress' };
/** Another person planned it, and the person who reads the list gets it. */
export const MY_RUN: ReportRunItem = { ...SENT_RUN, id: id('16'), name: 'Work for the board', recipientName: null, isOwn: false, canDownload: true };
export const ALL_RUNS = [WAITING_RUN, SENT_RUN, FAILED_RUN, REFUSED_RUN, HOMELESS_RUN, MY_RUN];

/** Answers for the plans, for the people who can get them, and for the deliveries of all plans or of one. */
export const onReportSchedules = (api: FakeApi): FakeApi => api.on({
  [`GET ${SCHEDULES}`]: () => ({ items: ALL_SCHEDULES, total: ALL_SCHEDULES.length }),
  [`GET ${SCHEDULES}/recipients`]: () => [ADA].map(({ id: value, displayName }) => ({ id: value, name: displayName })),
  [`GET ${RUNS}`]: (_body, _path, query) => {
    const only = query?.get('scheduleId');
    const items = only ? ALL_RUNS.filter(({ scheduleId }) => scheduleId === only) : ALL_RUNS;
    return { items, total: items.length };
  },
});
