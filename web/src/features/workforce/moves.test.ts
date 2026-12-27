import { expect, test } from 'vitest';
import type { WorkOrderStatus } from '../workOrders/workOrders';
import { movesOf } from './moves';

const NOBODY = { canWork: false, canReview: false, canCancel: false };

test.each<[WorkOrderStatus, string[]]>([
  ['Open', []],
  ['Assigned', ['Read', 'Started']],
  ['Viewed', ['Started']],
  ['InProgress', ['Paused', 'InReview']],
  ['OnHold', ['Started']],
  ['Postponed', []],
  ['PendingReview', []],
  ['Closed', []],
  ['Cancelled', []],
])('the person who does work that is %s can take it to %j', (status, columns) => {
  expect(movesOf({ ...NOBODY, status, canWork: true }).map(({ to }) => to)).toEqual(columns);
});

test('only the reviewer ends, returns and opens finished work again', () => {
  expect(movesOf({ ...NOBODY, status: 'PendingReview', canReview: true })).toEqual([
    { to: 'Finished', step: 'close' }, { to: 'Started', step: 'return' },
  ]);
  expect(movesOf({ ...NOBODY, status: 'Closed', canReview: true })).toEqual([{ to: 'Started', step: 'reopen' }]);
  expect(movesOf({ ...NOBODY, status: 'InProgress', canReview: true })).toEqual([]);
});

test('whoever may do nothing with the work gets no column, and a planner can cancel', () => {
  expect(movesOf({ ...NOBODY, status: 'InProgress' })).toEqual([]);
  expect(movesOf({ ...NOBODY, status: 'Open', canCancel: true })).toEqual([{ to: 'Cancelled', step: 'cancel' }]);
});
