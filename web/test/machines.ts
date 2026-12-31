import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';
import { CLEANING, WATER } from './workCatalog';

type Schemas = components['schemas'];

const id = (last: string) => `0199b3a0-0000-7000-8000-00000000${last}`;

export const CODES = `/orgs/${NORTH.id}/machine-codes`;

/** The motor stops by itself, so this code opens a downtime and one work order. */
export const OVERLOAD: Schemas['MachineCodeItem'] = {
  id: id('ea01'), sourceSystem: 'plant-control', code: 'F-12', meaning: 'Motor overload', isDowntime: true,
  workType: { id: CLEANING.id, key: CLEANING.key, name: CLEANING.name }, category: { id: WATER.id, name: WATER.name }, priority: 'VeryHigh',
  changedByName: 'Ada Yılmaz', createdAt: '2026-12-01T08:00:00Z', version: 4,
};
export const WARM: Schemas['MachineCodeItem'] = {
  ...OVERLOAD, id: id('ea02'), code: 'W-3', meaning: 'Bearing is warm', isDowntime: false, workType: null, category: null, priority: null, version: 2,
};
/** A machine sent it for the first time, and nobody has said yet what it means. */
export const UNNAMED: Schemas['MachineCodeItem'] = {
  ...WARM, id: id('ea03'), code: 'X-9', meaning: null, changedByName: null, version: 1,
};
export const ALL_CODES = [OVERLOAD, WARM, UNNAMED];

/** Answers for every page about machines. */
export function onMachines(api: FakeApi) {
  return api.on({
    [`GET ${CODES}`]: (_body, _path, query) => {
      const isNamed = query?.get('isNamed');
      const items = ALL_CODES.filter(({ meaning }) => !isNamed || String(meaning !== null) === isNamed);
      return { items, total: items.length };
    },
  });
}
