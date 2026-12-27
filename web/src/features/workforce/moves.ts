import type { Step } from '../workOrders/fulfilment';
import type { WorkColumn, WorkOrderDetails } from '../workOrders/workOrders';

/** A step to another column. The last five ask for something before they are sent. */
export interface Move { to: WorkColumn; step: Step | 'hold' | 'submit' | 'return' | 'reopen' | 'cancel' }

/**
 * Where work can go from its column, and the step that leads there. The server says who may work, review and cancel, and it
 * checks each step again. No step leads to work that is postponed, so that column takes nothing.
 */
export function movesOf({ status, canWork, canReview, canCancel }: Pick<WorkOrderDetails, 'status' | 'canWork' | 'canReview' | 'canCancel'>): Move[] {
  const moves: Move[] = [];
  if (canWork && status === 'Assigned') {
    moves.push({ to: 'Read', step: 'view' }, { to: 'Started', step: 'start' });
  }
  if (canWork && status === 'Viewed') {
    moves.push({ to: 'Started', step: 'start' });
  }
  if (canWork && status === 'InProgress') {
    moves.push({ to: 'Paused', step: 'hold' }, { to: 'InReview', step: 'submit' });
  }
  if (canWork && status === 'OnHold') {
    moves.push({ to: 'Started', step: 'resume' });
  }
  if (canReview && status === 'PendingReview') {
    moves.push({ to: 'Finished', step: 'close' }, { to: 'Started', step: 'return' });
  }
  if (canReview && status === 'Closed') {
    moves.push({ to: 'Started', step: 'reopen' });
  }
  if (canCancel) {
    moves.push({ to: 'Cancelled', step: 'cancel' });
  }
  return moves;
}
