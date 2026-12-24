import i18next, { type BackendModule, type i18n } from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';

export const LOCALES = ['en', 'tr', 'de', 'fr', 'es'] as const;
export type Locale = (typeof LOCALES)[number];

const FALLBACK = 'en';
const NAMESPACE = 'translation';
/** The texts inside the Astryx components, such as the buttons of a calendar. */
const COMPONENTS = 'astryx';
const STORAGE_KEY = 'proteofm.locale';

/** English comes with the app. The other languages are loaded when somebody uses them. */
const catalogues: Record<Exclude<Locale, 'en'>, () => Promise<{ default: object }>> = {
  tr: () => import('./locales/tr.json'),
  de: () => import('./locales/de.json'),
  fr: () => import('./locales/fr.json'),
  es: () => import('./locales/es.json'),
};

export function isLocale(value: unknown): value is Locale {
  return LOCALES.some((locale) => locale === value);
}

/** The first supported language in a list of preferences like that of the browser. */
export function chooseLocale(preferences: readonly string[]): Locale {
  return preferences.map((preference) => preference.toLowerCase().split('-')[0]).find(isLocale) ?? FALLBACK;
}

const componentCatalogues: typeof catalogues = {
  tr: () => import('@astryxdesign/core/locales/tr-TR.generated.js'),
  de: () => import('@astryxdesign/core/locales/de-DE.generated.js'),
  fr: () => import('@astryxdesign/core/locales/fr-FR.generated.js'),
  es: () => import('@astryxdesign/core/locales/es-ES.generated.js'),
};

const load = async (language: string, namespace: string): Promise<object> => {
  const source = namespace === COMPONENTS ? componentCatalogues : catalogues;
  return isLocale(language) && language !== FALLBACK ? (await source[language]()).default : {};
};

const loader: BackendModule = {
  type: 'backend',
  init: () => undefined,
  read: (language, namespace, done) => {
    load(language, namespace).then((texts) => done(null, texts), (error: Error) => done(error, false));
  },
};

/** Starts the texts of the app in a language. */
export async function startI18n(locale: Locale): Promise<i18n> {
  const instance = i18next.createInstance();
  await instance.use(loader).use(initReactI18next).init({
    lng: locale,
    fallbackLng: FALLBACK,
    supportedLngs: LOCALES,
    ns: [NAMESPACE, COMPONENTS],
    defaultNS: NAMESPACE,
    resources: { en: { [NAMESPACE]: en, [COMPONENTS]: {} } },
    partialBundledLanguages: true,
    interpolation: { escapeValue: false },
  });
  return instance;
}

/** The language before the sign-in: the last choice on this device, or else that of the browser. */
export function firstLocale(): Locale {
  const stored = window.localStorage.getItem(STORAGE_KEY);
  return isLocale(stored) ? stored : chooseLocale(navigator.languages);
}

export function rememberLocale(locale: Locale) {
  window.localStorage.setItem(STORAGE_KEY, locale);
}

/** The loaded texts of the Astryx components in a language. */
export function componentTexts(instance: i18n, locale: string): Record<string, string> {
  return (instance.getResourceBundle(locale, COMPONENTS) ?? {}) as Record<string, string>;
}
