import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { proportional } from '@astryxdesign/core/Table';
import { Text } from '@astryxdesign/core/Text';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, unwrap } from '../../api/client';
import { isConflict } from '../../api/queries';
import { sendOnce } from '../../api/sendOnce';
import { LOCALES } from '../../i18n';
import { ConfirmButton } from '../../shell/ConfirmButton';
import { Done } from '../../shell/Done';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { RecordTable } from '../../shell/RecordTable';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useDates } from '../../shell/useDates';
import { useFocusAfter } from '../../shell/useFocusAfter';
import { useOrgId } from '../assets/assets';
import { TermForm } from './TermForm';
import { glossaryKey, MOST_TERMS, settingsKey, useTranslationSettings, type Glossary, type GlossaryTerm } from './translations';
import { useKeptStart } from './useKeptStart';

/** The narrowest columns, in pixels. On a phone the table scrolls inside its own frame. */
const TERM_WIDTH = 140;
const TEXTS_WIDTH = 220;
const ACTIONS_WIDTH = 200;

type Row = GlossaryTerm & { id: string; index: number } & Record<string, unknown>;
/** The line that is open. Without an index it is a new one. */
interface Open { index: number | null; before: GlossaryTerm; term: GlossaryTerm }

const NEW_TERM: GlossaryTerm = { term: '', texts: {} };
const isSame = (one: unknown, other: unknown) => JSON.stringify(one) === JSON.stringify(other);
const isSameWord = (one: string, other: string) => one.toLowerCase() === other.toLowerCase();

/** Without empty words, because an empty word is no translation. */
const cleaned = ({ term, texts }: GlossaryTerm): GlossaryTerm => ({
  term: term.trim(),
  texts: Object.fromEntries(Object.entries(texts).flatMap(([language, text]) => (text.trim() === '' ? [] : [[language, text.trim()]]))),
});

function Terms({ terms, isLocked, onChange, onRemove }: {
  terms: readonly GlossaryTerm[]; isLocked: boolean; onChange: (index: number) => void; onRemove: (index: number) => void;
}) {
  const { t } = useTranslation();
  return (
    <RecordTable<Row>
      aria-label={t('translations.tab.glossary')}
      data={terms.map((term, index) => ({ ...term, index, id: term.term }))}
      idKey="id"
      columns={[
        { key: 'term', header: t('translations.term'), width: proportional(1, { minWidth: TERM_WIDTH }), renderCell: ({ term }) => <Text>{term}</Text> },
        {
          key: 'texts', header: t('translations.words'), width: proportional(2, { minWidth: TEXTS_WIDTH }),
          renderCell: ({ texts }) => (
            <VStack gap={0}>
              {LOCALES.flatMap((locale) => (texts[locale] === undefined ? [] : [(
                <Text key={locale}>{t(`language.${locale}`)}: <span lang={locale}>{texts[locale]}</span></Text>
              )]))}
            </VStack>
          ),
        },
        {
          key: 'actions', header: t('members.actions'), width: proportional(1, { minWidth: ACTIONS_WIDTH }),
          renderCell: ({ index, term }) => (
            <HStack gap={2} wrap="wrap">
              <Button label={t('translations.changeName', { term })} variant="ghost" isDisabled={isLocked} onClick={() => onChange(index)}>
                {t('translations.change')}
              </Button>
              <Button label={t('translations.removeName', { term })} variant="ghost" isDisabled={isLocked} onClick={() => onRemove(index)}>
                {t('common.remove')}
              </Button>
            </HStack>
          ),
        },
      ]}
    />
  );
}

function GlossaryForm({ glossary, newest, sourceLanguage, onPublished, onTake, onReload }: {
  /** What the draft started with. */
  glossary: Glossary;
  newest: Glossary;
  sourceLanguage: string;
  onPublished: () => void;
  onTake: (glossary: Glossary) => void;
  onReload: () => Promise<unknown>;
}) {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const orgId = useOrgId();
  const client = useQueryClient();
  const [terms, setTerms] = useState(glossary.terms);
  const [open, setOpen] = useState<Open | null>(null);
  const addButton = useRef<HTMLButtonElement>(null);
  const publish = useMutation({
    mutationFn: async () => {
      const body = { number: glossary.number, terms };
      await sendOnce(['glossary', orgId, body], (headers) => (
        unwrap(api.POST('/api/v1/orgs/{orgId}/settings/translations/glossary', { params: { path: { orgId } }, body, headers }))
      ));
      onPublished();
      await Promise.all([onReload(), client.invalidateQueries({ queryKey: settingsKey(orgId) })]);
    },
  });
  useFocusAfter(open !== null);

  const isChanged = !isSame(terms, glossary.terms);
  const isUnsaved = !publish.isPending && (isChanged || (open !== null && !isSame(open.term, open.before)));
  const isLocked = open !== null || publish.isPending;
  const canTake = !isUnsaved && !publish.isPending;
  useEffect(() => {
    if (canTake) {
      onTake(newest);
    }
  }, [canTake, newest, onTake]);
  const keep = () => {
    if (open) {
      const term = cleaned(open.term);
      setTerms(open.index === null ? [...terms, term] : terms.map((other, index) => (index === open.index ? term : other)));
      setOpen(null);
    }
  };
  return (
    <VStack gap={4}>
      <UnsavedChanges isUnsaved={isUnsaved} />
      <Text type="supporting">
        {glossary.publishedAt
          ? t('translations.version', { number: glossary.number, time: dateTime(glossary.publishedAt) })
          : t('translations.noVersion')}
      </Text>
      <ProblemBanner
        error={publish.error}
        endContent={isConflict(publish.error) ? (
          <ConfirmButton label={t('common.reload')} question={t('translations.reloadQuestion')} onConfirm={onReload} />
        ) : undefined}
      />
      <Unconfirmed error={publish.error} />
      {isChanged && <Banner status="warning" container="card" title={t('translations.draft')} />}
      {open && (
        <TermForm
          key={open.index ?? 'new'}
          term={open.term}
          isNew={open.index === null}
          sourceLanguage={sourceLanguage}
          isTaken={(word) => terms.some(({ term }, index) => index !== open.index && isSameWord(term, word))}
          onChange={(term) => setOpen({ ...open, term })}
          onKeep={keep}
          onCancel={() => setOpen(null)}
        />
      )}
      {terms.length === 0
        ? <EmptyState title={t('translations.noTerms')} description={t('translations.noTermsHelp')} headingLevel={2} />
        : (
          <Terms
            terms={terms} isLocked={isLocked}
            onChange={(index) => {
              const term = terms[index] ?? NEW_TERM;
              setOpen({ index, before: term, term });
            }}
            onRemove={(removed) => {
              setTerms(terms.filter((_term, index) => index !== removed));
              // The button of the line goes with it, and the focus must stay near the list.
              addButton.current?.focus();
            }}
          />
        )}
      <HStack gap={2} wrap="wrap">
        <Button
          ref={addButton} label={t('translations.addTerm')} isDisabled={isLocked || terms.length >= MOST_TERMS}
          onClick={() => setOpen({ index: null, before: NEW_TERM, term: NEW_TERM })}
        />
        <Button
          label={t('translations.publish')} variant="primary" isDisabled={open !== null || !isChanged} isLoading={publish.isPending}
          onClick={() => publish.mutate()}
        />
      </HStack>
    </VStack>
  );
}

/** The words that the organization has decided on. Every change of the list is a new version. */
export function GlossaryTab() {
  const { t } = useTranslation();
  const orgId = useOrgId();
  const [isPublished, setIsPublished] = useState(false);
  const glossary = useQuery({
    queryKey: glossaryKey(orgId),
    queryFn: ({ signal }) => unwrap(api.GET('/api/v1/orgs/{orgId}/settings/translations/glossary', { params: { path: { orgId } }, signal })),
  });
  const settings = useTranslationSettings();
  const { start, take, reload } = useKeptStart(glossary);
  const error = glossary.error ?? settings.error;
  return (
    <>
      <Text type="supporting">{t('translations.glossaryHelp')}</Text>
      <ProblemBanner error={error} />
      {!(glossary.data && settings.data) && !error && <Spinner label={t('common.loading')} />}
      {isPublished && <Done text={t('translations.published')} />}
      {/* The draft starts again with the published terms. */}
      {start && glossary.data && settings.data && (
        <GlossaryForm
          key={start.number} glossary={start} newest={glossary.data} sourceLanguage={settings.data.sourceLanguage}
          onPublished={() => setIsPublished(true)} onTake={take} onReload={reload}
        />
      )}
    </>
  );
}
