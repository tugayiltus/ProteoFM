import type { components } from '../src/api/schema';
import { WAITING_CLEANING } from './cleaning';
import { WASTE_WATER } from './environment';
import { LEAK } from './requests';
import { MISSED_PATROL, OPEN_INCIDENT } from './security';
import { PUMP_CHECK } from './workOrders';

type NotificationItem = components['schemas']['NotificationItem'];
type NotificationPreferences = components['schemas']['NotificationPreferences'];

const id = (end: string) => `0199b3a0-0000-7000-8000-00000000${end}`;

export const COMMENTED: NotificationItem = {
  id: id('f101'), kind: 'Commented', actorName: 'Bora Kaya', workOrderId: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title,
  createdAt: '2026-12-25T09:00:00Z', readAt: null,
};
/** A decision about a request. Its link leads to the portal, which does not say who decided. */
export const APPROVED: NotificationItem = {
  id: id('f102'), kind: 'RequestApproved', actorName: null, workOrderId: LEAK.id, number: LEAK.number, title: LEAK.title,
  createdAt: '2026-12-24T09:00:00Z', readAt: '2026-12-24T10:00:00Z',
};
/** The person may not see this work any more. */
export const HIDDEN: NotificationItem = {
  id: id('f103'), kind: 'Assigned', actorName: null, workOrderId: null, number: null, title: null, createdAt: '2026-12-23T09:00:00Z', readAt: null,
};
/** About a file instead of a work. */
export const REFUSED_FILE: NotificationItem = {
  id: id('f104'), kind: 'FileRefused', actorName: null, workOrderId: null, number: null, title: 'invoice.pdf',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** About a correction. It leads to the finding, not to the work behind it. */
export const LATE_CORRECTION: NotificationItem = {
  id: id('f105'), kind: 'FindingOverdue', actorName: null, workOrderId: PUMP_CHECK.id, findingId: id('c101'), number: null, title: 'The seal leaks',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** The day of a control comes near. It leads to the plan of the control. */
export const DUE_CONTROL: NotificationItem = {
  id: id('f106'), kind: 'ControlDue', actorName: null, workOrderId: null, controlPlanId: id('d101'), number: null, title: 'Yearly pressure test',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
export const ENDING_CERTIFICATE: NotificationItem = {
  id: id('f107'), kind: 'CertificateEnding', actorName: null, workOrderId: null, certificateId: id('d201'), number: null, title: 'Pressure vessel certificate',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** About a round of cleaning, which has no work behind it. */
export const LATE_CLEANING: NotificationItem = {
  id: id('f108'), kind: 'CleaningRoundLate', actorName: null, workOrderId: null, cleaningRoundId: WAITING_CLEANING.id, number: null, title: 'Laboratory cleaning',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** A patrol did not visit all of its points in time. */
export const MISSED_POINT: NotificationItem = {
  id: id('f113'), kind: 'PatrolPointMissed', actorName: null, workOrderId: null, patrolRoundId: MISSED_PATROL.id, number: null, title: 'Night patrol',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** About an incident. The server names neither the incident nor a person. */
export const NEW_INCIDENT: NotificationItem = {
  id: id('f114'), kind: 'IncidentReported', actorName: null, workOrderId: null, incidentId: OPEN_INCIDENT.id, number: null, title: null,
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** A technician asks for free days. It leads to the leave of the site. */
export const ASKED_LEAVE: NotificationItem = {
  id: id('f109'), kind: 'LeaveRequested', actorName: 'Can Demir', workOrderId: null, number: null, title: null,
  leave: { id: id('f901'), name: 'Can Demir', firstDay: '2027-01-20', lastDay: '2027-01-22' }, createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** The person who asked reads the decision beside the own leave. */
export const GRANTED_LEAVE: NotificationItem = { ...ASKED_LEAVE, id: id('f110'), kind: 'LeaveApproved', actorName: null };
/** About an order that somebody has to decide. There is no work behind it. */
export const LOW_STOCK: NotificationItem = {
  id: id('f111'), kind: 'StockLow', actorName: null, workOrderId: null, proposalId: id('b601'), number: null, title: 'Shaft seal',
  createdAt: '2026-12-26T10:00:00Z', readAt: null,
};
/** About a message. It says who wrote and where, never what. */
export const NEW_MESSAGE: NotificationItem = {
  id: id('f112'), kind: 'MessageReceived', actorName: 'Bora Kaya', workOrderId: null, conversationId: id('e201'), number: null, title: 'Workshop',
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** About a permit. It leads to its work and names neither the permit nor a person. */
export const WAITING_PERMIT: NotificationItem = {
  id: id('f111'), kind: 'WorkPermitSubmitted', actorName: null, workOrderId: PUMP_CHECK.id, number: PUMP_CHECK.number, title: PUMP_CHECK.title,
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
/** A record is missing. It leads to the obligation and names no person. */
export const MISSING_RECORD: NotificationItem = {
  id: id('f112'), kind: 'EnvironmentBreached', actorName: null, workOrderId: null, number: null, environmentObligationId: WASTE_WATER.item.id, title: WASTE_WATER.item.name,
  createdAt: '2026-12-26T09:00:00Z', readAt: null,
};
export const NOTIFICATIONS = [COMMENTED, APPROVED, HIDDEN];

export const PREFERENCES: NotificationPreferences = { comments: true, mentions: true, overdue: true, status: true, stock: true, email: false };
