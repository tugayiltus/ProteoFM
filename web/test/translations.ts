import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';

type Settings = components['schemas']['TranslationSettingsItem'];
type Item = components['schemas']['TranslationItem'];
type Glossary = components['schemas']['Glossary'];

const ORG = `/orgs/${NORTH.id}`;
export const SETTINGS = `${ORG}/settings/translations`;
export const GLOSSARY = `${SETTINGS}/glossary`;
export const REVIEW = `${ORG}/translations/review`;
export const READ = `POST ${ORG}/translations/read`;

/** What an organization has before anybody turns the translation on. */
export const TRANSLATION_OFF: Settings = {
  isOn: false, sourceLanguage: 'en', targetLanguages: [], provider: 'LibreTranslate', address: null, hasKey: false,
  needsReview: false, sendsSensitive: false, glossaryNumber: 0, version: 0,
};
export const TRANSLATION_ON: Settings = {
  ...TRANSLATION_OFF, isOn: true, targetLanguages: ['de', 'tr'], address: 'https://translate.north.test', hasKey: true,
  needsReview: true, glossaryNumber: 2, version: 4,
};
export const TERMS: Glossary = {
  number: 2, publishedAt: '2027-01-04T08:00:00Z',
  terms: [
    { term: 'Air handling unit', texts: { de: 'Lüftungsgerät', tr: 'Klima santrali' } },
    { term: 'Chiller', texts: { de: 'Kältemaschine' } },
  ],
};

const PUMP = { id: '0198d000-0000-7000-8000-000000000001', translation: '0198d000-0000-7000-8000-000000000011' };
const STEP = { id: '0198d000-0000-7000-8000-000000000002', part: '0198d000-0000-7000-8000-000000000003', translation: '0198d000-0000-7000-8000-000000000012' };
/** A translation of the machine that waits for a person. */
export const WAITING_TITLE: Item = {
  kind: 'Work', id: PUMP.id, partId: PUMP.id, state: 'Machine', language: 'de', sourceLanguage: 'en', sourceVersion: 'a1',
  original: { description: 'Pump P-101 leaks 5 l per hour.', title: 'Pump leaks' },
  texts: { description: 'Pumpe P-101 verliert 5 l pro Stunde.', title: 'Pumpe leckt' },
  code: null, translationId: PUMP.translation, version: 2,
};
/** The answer of the server was refused, so a person has to write this one. */
export const FAILED_STEP: Item = {
  kind: 'Instruction', id: STEP.id, partId: STEP.part, state: 'Failed', language: 'tr', sourceLanguage: 'en', sourceVersion: 'b1',
  original: { label: 'Which valve is closed?', 'option.1': 'Valve V-1' },
  texts: null, code: 'translation.changed_terms', translationId: STEP.translation, version: 3,
};

export function onTranslations(api: FakeApi): FakeApi {
  return api.on({ [`GET ${SETTINGS}`]: () => TRANSLATION_ON, [`GET ${GLOSSARY}`]: () => TERMS, [`GET ${REVIEW}`]: () => [WAITING_TITLE, FAILED_STEP] });
}
