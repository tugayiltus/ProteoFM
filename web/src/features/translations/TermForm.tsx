import { Button } from '@astryxdesign/core/Button';
import { Card } from '@astryxdesign/core/Card';
import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useEffect, useRef, useState, type SyntheticEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { LOCALES, type Locale } from '../../i18n';
import { focusFirstWrong } from '../../shell/useForm';
import { LONGEST, type GlossaryTerm } from './translations';

type Fault = 'needed' | 'twice' | 'noText';

interface Props {
  term: GlossaryTerm;
  isNew: boolean;
  sourceLanguage: string;
  /** Whether another line of the glossary has this term. */
  isTaken: (term: string) => boolean;
  onChange: (term: GlossaryTerm) => void;
  onKeep: () => void;
  onCancel: () => void;
}

/** One term with its words in the other languages. Nothing leaves this form before the next version is published. */
export function TermForm({ term, isNew, sourceLanguage, isTaken, onChange, onKeep, onCancel }: Props) {
  const { t } = useTranslation();
  const form = useRef<HTMLFormElement>(null);
  const heading = useRef<HTMLHeadingElement>(null);
  const [fault, setFault] = useState<Fault | null>(null);
  const [refusals, setRefusals] = useState(0);
  const languages = LOCALES.filter((locale) => locale !== sourceLanguage);

  useEffect(() => heading.current?.focus(), []);
  useEffect(() => {
    if (refusals > 0) {
      focusFirstWrong(form.current);
    }
  }, [refusals]);

  const faultOf = (): Fault | null => {
    if (term.term.trim() === '') {
      return 'needed';
    }
    if (isTaken(term.term.trim())) {
      return 'twice';
    }

    return Object.values(term.texts).some((text) => text.trim() !== '') ? null : 'noText';
  };
  const keep = (event: SyntheticEvent) => {
    event.preventDefault();
    const found = faultOf();
    setFault(found);
    if (found) {
      setRefusals((count) => count + 1);
    } else {
      onKeep();
    }
  };
  const change = (next: GlossaryTerm) => {
    setFault(null);
    onChange(next);
  };
  const statusOf = (isWrong: boolean) => (fault !== null && isWrong
    ? { status: { type: 'error' as const, message: t(`translations.termFault.${fault}`) } }
    : {});
  const setText = (language: Locale, text: string) => change({ ...term, texts: { ...term.texts, [language]: text } });
  return (
    <Card>
      <form ref={form} noValidate onSubmit={keep}>
        <VStack gap={4}>
          <Heading level={2} ref={heading} tabIndex={-1}>{t(isNew ? 'translations.newTerm' : 'translations.changeTerm')}</Heading>
          <TextInput
            label={t('translations.term')} description={t('translations.termHelp')} isRequired value={term.term}
            onChange={(value) => change({ ...term, term: value.slice(0, LONGEST.term) })}
            {...statusOf(fault !== 'noText')}
          />
          <Text type="supporting">{t('translations.termTexts')}</Text>
          {languages.map((language, index) => (
            <TextInput
              key={language} label={t(`language.${language}`)} value={term.texts[language] ?? ''}
              onChange={(value) => setText(language, value.slice(0, LONGEST.term))}
              {...statusOf(fault === 'noText' && index === 0)}
            />
          ))}
          <HStack gap={2} wrap="wrap">
            <Button label={t('translations.keepTerm')} type="submit" />
            <Button label={t('common.cancel')} variant="ghost" onClick={onCancel} />
          </HStack>
        </VStack>
      </form>
    </Card>
  );
}
