import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { expect, test } from 'vitest';
import { workOrderAction } from './workOrders';

const MODULES = join(import.meta.dirname, '../../../../src/ProteoFM.Modules');

/** The actions in the calls that write the history of work. The closing of work goes through a helper named Record. */
const written = (source: string) => [...source.matchAll(/\b(Audit|Record)\(([^;]*)/g)]
  .filter(([, call, given]) => call === 'Record' || given?.includes('WorkOrder.Subject'))
  .flatMap(([, , given]) => [...(given ?? '').matchAll(/"((?:work_order|request|sla)\.[a-z_]+)"/g)].map(([, action]) => action ?? ''));

test('each action that the server writes for work has a text of its own in the history', () => {
  const actions = new Set(readdirSync(MODULES, { recursive: true, encoding: 'utf8' })
    .filter((file) => file.endsWith('.cs'))
    .flatMap((file) => written(readFileSync(join(MODULES, file), 'utf8'))));

  // The three ways to write an action: with a call on one line, with one on several lines, and through the helper.
  expect([...actions]).toEqual(expect.arrayContaining(['work_order.started', 'work_order.dependent_added', 'work_order.closed']));
  expect([...actions].filter((action) => action !== 'work_order.updated' && workOrderAction(action) === 'updated')).toEqual([]);
});
