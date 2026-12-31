import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';

type Settings = components['schemas']['AssistanceSettingsItem'];

const ORG = `/orgs/${NORTH.id}`;
export const ASSISTANCE = `${ORG}/settings/assistance`;

/** What an organization has before anybody turns something on. */
export const ASSISTANCE_OFF: Settings = {
  transcription: { isOn: false, address: null, hasKey: false },
  drafting: { isOn: false, address: null, hasKey: false },
  sendsSensitive: false, version: 0,
};
export const ASSISTANCE_ON: Settings = {
  transcription: { isOn: true, address: 'https://speech.north.test', hasKey: true },
  drafting: { isOn: true, address: 'https://drafts.north.test', hasKey: false },
  sendsSensitive: false, version: 3,
};

export function onAssistance(api: FakeApi): FakeApi {
  return api.on({ [`GET ${ASSISTANCE}`]: () => ASSISTANCE_ON });
}
