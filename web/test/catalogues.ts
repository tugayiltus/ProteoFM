import { LOCALES, type Locale } from '../src/i18n';

export type Tree = { [key: string]: string | Tree | string[] };
export type Catalogues = Record<Locale, Tree>;

/** The texts of a catalogue by key. The parts of a list count as keys as well. */
export const flatten = (tree: Tree | string[], prefix = ''): [string, string][] => Object.entries(tree).flatMap(([key, value]) =>
  typeof value === 'string' ? [[prefix + key, value] as [string, string]] : flatten(value, `${prefix}${key}.`));

const pluralForm = /_(zero|one|two|few|many|other)$/;
const nameOf = (key: string) => key.replace(pluralForm, '');
// The client writes {{name}} and <0>, the server writes {name}.
const placeholders = (text: string) => (text.match(/\{\{?\w+\}?\}|<\/?\d+>/g) ?? []).sort().join(' ');

/** Words that carry no subject, and that none of the other four languages has. */
const TYPICAL: Record<Locale, string> = {
  tr: 'bir bu için ile olarak değil veya daha her sonra önce gibi kadar yok var henüz lütfen',
  en: 'the this that with from your you were are is has have and for only by it its they',
  de: 'der das dem ein eine einen einer und ist sind nicht mit von für wird werden sie ihr ihre zum zur auf oder kein keine',
  fr: 'les une est sont pas avec pour vous votre vos cette ce dans sur ou aucun aucune aux',
  es: 'los las una del está están con desde puede por sus más ningún ninguna usted esta este',
};
const typical = new Map(LOCALES.map((locale) => [locale, new Set(TYPICAL[locale].split(' '))]));
/** Letters that only Turkish has. */
const TURKISH = 'ğışİĞŞ';
/** From this many words on, two languages do not share a text by chance. */
const SENTENCE_WORDS = 4;
// The small form of the Turkish capital with a dot keeps its dot as a second sign, which would split the word.
const wordsOf = (text: string) => text.toLowerCase().replaceAll('\u0307', '').match(/\p{L}+/gu) ?? [];

function languageProblems(locale: Locale, key: string, text: string, catalogues: Record<Locale, Map<string, string>>): string[] {
  const words = wordsOf(text.replace(/\{\{?\w+\}?\}/g, ' '));
  const count = (language: Locale) => words.filter((word) => typical.get(language)?.has(word)).length;
  const others = LOCALES.filter((other) => other !== locale);
  const problems = others
    .filter((other) => words.length >= SENTENCE_WORDS && catalogues[other].get(key) === text)
    .map((other) => `${key}: the same text as in ${other}`);
  const foreign = others.find((other) => count(other) > count(locale));
  if (foreign) {
    problems.push(`${key}: reads like ${foreign}`);
  }

  if (locale !== 'tr' && [...text].some((letter) => TURKISH.includes(letter))) {
    problems.push(`${key}: letters of Turkish`);
  }

  return problems;
}

/**
 * Everything that is wrong with the texts of the five languages. An empty list lets a release through.
 * A format is no text for people: it may be the same in several languages.
 */
export function problemsOf(trees: Catalogues, formats: readonly string[] = []): string[] {
  const catalogues = Object.fromEntries(LOCALES.map((locale) => [locale, new Map(flatten(trees[locale]))])) as Record<Locale, Map<string, string>>;
  const english = catalogues.en;
  const names = new Set([...english.keys()].map(nameOf));
  return LOCALES.flatMap((locale) => {
    const texts = catalogues[locale];
    const found = new Set([...texts.keys()].map(nameOf));
    const plurals = new Set([...texts.keys(), ...english.keys()].filter((key) => pluralForm.test(key)).map(nameOf));
    const forms = new Intl.PluralRules(locale).resolvedOptions().pluralCategories;
    const problems = [
      ...[...names].filter((name) => !found.has(name)).map((name) => `${name}: missing key`),
      ...[...found].filter((name) => !names.has(name)).map((name) => `${name}: unknown key`),
      ...[...plurals].filter((name) => found.has(name)).flatMap((name) =>
        forms.filter((form) => !texts.has(`${name}_${form}`)).map((form) => `${name}: missing plural form ${form}`)),
    ];
    for (const [key, text] of texts) {
      if (text.trim() === '') {
        problems.push(`${key}: empty text`);
      }

      if (text !== text.normalize('NFC')) {
        problems.push(`${key}: letters in parts`);
      }

      const original = english.get(key) ?? english.get(`${nameOf(key)}_other`) ?? '';
      if (placeholders(text) !== placeholders(original)) {
        problems.push(`${key}: other placeholders than in English`);
      }

      if (!formats.includes(key)) {
        problems.push(...languageProblems(locale, key, text, catalogues));
      }
    }

    return problems.map((problem) => `${locale} ${problem}`);
  });
}

/** Pictures with words of the product live here: `web/src/pictures/<english-key>`. */
const PICTURE_FOLDER = 'pictures/';
const PICTURE = /\.(svg|png|jpe?g|webp|avif|gif)$/;

/**
 * What is wrong with the pictures of the client. A picture is either one drawing without words, below texts that the page
 * writes, or one variant for each language: `<key>.<extension>` or `<key>.<locale>.<extension>`.
 */
export function pictureProblems(files: readonly string[], read: (file: string) => string): string[] {
  const pictures = files.filter((file) => PICTURE.test(file));
  const inFolder = pictures.filter((file) => file.startsWith(PICTURE_FOLDER));
  const variants = new Map<string, string[]>();
  const problems = pictures.filter((file) => !file.startsWith(PICTURE_FOLDER)).map((file) => `${file}: outside ${PICTURE_FOLDER}`);
  for (const file of inFolder) {
    const [, key, locale] = /^([a-z0-9-]+)(?:\.([a-z]+))?\.\w+$/.exec(file.slice(PICTURE_FOLDER.length)) ?? [];
    if (!key || (locale && !LOCALES.some((known) => known === locale))) {
      problems.push(`${file}: no English key with a known language`);
    } else if (locale) {
      variants.set(key, [...variants.get(key) ?? [], locale]);
    } else if (file.endsWith('.svg') && /<(text|foreignObject)\b/.test(read(file))) {
      problems.push(`${file}: words in a picture for all languages`);
    }
  }

  for (const [key, found] of variants) {
    problems.push(...LOCALES.filter((locale) => !found.includes(locale)).map((locale) => `${key}: missing picture for ${locale}`));
  }

  return problems;
}
