import type { components } from '../src/api/schema';
import type { FakeApi } from './fakeApi';
import { NORTH } from './people';

type Settings = components['schemas']['TranslationSettingsItem'];
type Glossary = components['schemas']['Glossary'];

const ORG = `/orgs/${NORTH.id}`;
export const SETTINGS = `${ORG}/settings/translations`;
export const GLOSSARY = `${SETTINGS}/glossary`;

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

export function onTranslations(api: FakeApi): FakeApi {
  return api.on({ [`GET ${SETTINGS}`]: () => TRANSLATION_ON, [`GET ${GLOSSARY}`]: () => TERMS });
}
