import type { components } from '../src/api/schema';
import { problem, type FakeApi } from './fakeApi';
import { CLIP } from './files';
import { NORTH } from './people';

type Settings = components['schemas']['AssistanceSettingsItem'];
type Transcript = components['schemas']['TranscriptItem'];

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

const id = (end: string) => `0199b3a0-0000-7000-8000-0000000f5${end}`;

export const TRANSCRIPTS = `${ORG}/transcripts`;
/** What the machine heard, with a mistake that a person has to find. */
export const HEARD: Transcript = {
  id: id('001'), file: { ...CLIP, id: id('002'), name: 'leak.ogg', contentType: 'audio/ogg' }, language: 'en', state: 'Done',
  machineText: 'The lamp in the boiler room leaks.', text: 'The lamp in the boiler room leaks.', requestId: null,
  createdAt: '2026-12-30T08:00:00Z', version: 2,
};
/** The answers for one recording: how it is kept, and what became of it. */
export const onRecording = (api: FakeApi, transcript: Transcript = HEARD) => api.on({
  [`POST ${TRANSCRIPTS}`]: () => Response.json({ ...transcript, state: 'Waiting', machineText: null, text: '', version: 1 }, { status: 201 }),
  [`GET ${TRANSCRIPTS}/${transcript.id}`]: () => transcript,
  [`DELETE ${TRANSCRIPTS}/${transcript.id}`]: () => undefined,
});
/** A recording that no machine has written down. */
export const notHeard = (state: Transcript['state']): Transcript => ({ ...HEARD, state, machineText: null, text: '' });
export const FULL = problem(409, 'transcript.limit');

export function onAssistance(api: FakeApi): FakeApi {
  return api.on({ [`GET ${ASSISTANCE}`]: () => ASSISTANCE_ON });
}
