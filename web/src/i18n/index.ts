import i18next, { type BackendModule, type i18n } from 'i18next';
import { initReactI18next } from 'react-i18next';
import en from './locales/en.json';

export const LOCALES = ['en', 'tr', 'de', 'fr', 'es'] as const;
export type Locale = (typeof LOCALES)[number];

/** The language of a text that a catalogue lacks. The checks keep that from happening. */
const FALLBACK = 'en';
/** The language when nobody names one. The server ends with the same. */
const DEFAULT: Locale = 'tr';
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

interface Wishes {
  /** The choice that is open in this tab. */
  open: string | null;
  /** The saved choice of the person, or of the device before the sign-in. */
  saved: string | null;
  /** The languages of the browser, the preferred one first. */
  browser: readonly string[];
  /** Known only after the sign-in. */
  organization?: string;
}

/** The first supported language in the order of the choice, or else Turkish. */
export function chooseLocale({ open, saved, browser, organization }: Wishes): Locale {
  return [open, saved, ...browser, organization].map((wish) => wish?.toLowerCase().split('-')[0]).find(isLocale) ?? DEFAULT;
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

const readLocale = (storage: Storage): Locale | null => {
  const stored = storage.getItem(STORAGE_KEY);
  return isLocale(stored) ? stored : null;
};

const listeners = new Set<() => void>();
const announce = () => listeners.forEach((listener) => listener());

/**
 * The choice that is open in this tab. It stays through the sign-in at an identity provider, and until it is the saved
 * choice of the person. Another tab, and the next person on this device, do not get it.
 */
export const openChoice = {
  read: () => readLocale(window.sessionStorage),
  /** The device keeps the choice as well, for its pages before the sign-in. */
  set: (locale: Locale) => {
    window.localStorage.setItem(STORAGE_KEY, locale);
    window.sessionStorage.setItem(STORAGE_KEY, locale);
    announce();
  },
  forget: () => {
    window.sessionStorage.removeItem(STORAGE_KEY);
    announce();
  },
  subscribe: (listener: () => void) => {
    listeners.add(listener);
    return () => { listeners.delete(listener); };
  },
};

/** What somebody chose before the sign-in: in this tab, or earlier on this device. */
export const choiceOfDevice = (): Locale | null => openChoice.read() ?? readLocale(window.localStorage);

/** The language before the sign-in. */
export const firstLocale = (): Locale =>
  chooseLocale({ open: openChoice.read(), saved: readLocale(window.localStorage), browser: navigator.languages });

/** The loaded texts of the Astryx components in a language. */
export function componentTexts(instance: i18n, locale: string): Record<string, string> {
  return (instance.getResourceBundle(locale, COMPONENTS) ?? {}) as Record<string, string>;
}
