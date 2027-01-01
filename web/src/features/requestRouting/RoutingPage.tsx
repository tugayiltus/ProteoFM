import { AlertDialog } from '@astryxdesign/core/AlertDialog';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Link } from '@astryxdesign/core/Link';
import { List, ListItem } from '@astryxdesign/core/List';
import { Pagination } from '@astryxdesign/core/Pagination';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { UnreadEntries, useUnreadEntries } from '../../shell/unreadEntries';
import { PAGE_SIZE } from '../../shell/useAddressFilter';
import { useDates } from '../../shell/useDates';
import { RuleConflictDialog } from './RuleConflictDialog';
import { RuleEditor } from './RuleEditor';
import { RuleList } from './RuleList';
import { contradictionOf, faultsOf, ROUTING_PREVIEW_ADDRESS, routingVersionAddress, useRouting, useRoutingVersions, type RoutingDraft } from './routing';
import { useRoutingEditor } from './useRoutingEditor';
import { useRoutingNames } from './useRoutingNames';

/** The narrowest column of the editor, in pixels. On a phone the rule stands below the list. */
const COLUMN_WIDTH = 280;

function Versions() {
  const { t } = useTranslation();
  const { dateTime } = useDates();
  const [page, setPage] = useState(1);
  const { data, error } = useRoutingVersions(page);
  return (
    <SettingsGroup title={t('requestCatalog.versions')} help={t('requestRouting.versionsHelp')}>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data?.items.length === 0 && <Text color="secondary">{t('requestRouting.notPublished')}</Text>}
      {data && data.items.length > 0 && (
        <List aria-label={t('requestCatalog.versions')} hasDividers>
          {data.items.map(({ id, number, publishedAt }) => (
            <ListItem key={id} label={t('requestRouting.version', { number })} description={<Text type="supporting">{dateTime(publishedAt)}</Text>} href={routingVersionAddress(number)} />
          ))}
        </List>
      )}
      {data && data.total > PAGE_SIZE && <Pagination label={t('checks.pages', { list: t('requestCatalog.versions') })} page={page} onChange={setPage} totalItems={data.total} pageSize={PAGE_SIZE} />}
    </SettingsGroup>
  );
}

/** Two rules that fit the same requests and want different things. Each name leads to its rule. */
function Contradiction({ rules, onChoose }: { rules: { id: string; name: string }[]; onChoose: (id: string) => void }) {
  const { t } = useTranslation();
  return rules.length > 0 && (
    <List header={<Text weight="semibold">{t('requestRouting.contradiction')}</Text>} aria-label={t('requestRouting.contradiction')} hasDividers>
      {rules.map(({ id, name }) => <ListItem key={id} label={name.trim() || t('requestRouting.unnamed')} onClick={() => onChoose(id)} />)}
    </List>
  );
}

/** Writes the rules that say who gets a request and who has to agree. */
export default function RoutingPage() {
  const { t } = useTranslation();
  // Once it is open, the editor stays: closing it would throw away what is not saved.
  const [start, setStart] = useState<RoutingDraft | null>(null);
  const draft = useRouting(!start);
  // Rules from an earlier visit can be old. Only fresh ones are the start.
  if (!start && draft.isSuccess && draft.isFetchedAfterMount && !draft.isFetching) {
    setStart(draft.data);
  }

  if (start) {
    return <RoutingEditor start={start} />;
  }

  return (
    <Page title={t('requestRouting.title')}>
      <ProblemBanner error={draft.error} />
      {!draft.error && <Spinner label={t('common.loading')} />}
    </Page>
  );
}

function RoutingEditor({ start }: { start: RoutingDraft }) {
  const { t } = useTranslation();
  const editor = useRoutingEditor(start);
  const { hasUnread, report } = useUnreadEntries();
  const { rules, change, isUnsaved } = editor;
  const names = useRoutingNames(rules);
  const [place, setPlace] = useState<{ id: string | null; isAdding: boolean; visit: number }>({ id: null, isAdding: false, visit: 0 });
  const [isAsking, setIsAsking] = useState(false);
  const chosen = rules.find(({ id }) => id === place.id);
  const go = (id: string | null, isAdding = false) => setPlace(({ visit }) => ({ id, isAdding, visit: visit + 1 }));
  const faults = faultsOf(editor.error);
  const contradiction = contradictionOf(editor.error);
  const faulty = [...Object.keys(faults), ...contradiction];
  return (
    <Page
      title={t('requestRouting.title')}
      actions={(
        <>
          <Button label={t('common.save')} variant="primary" isDisabled={!isUnsaved || hasUnread || editor.isBusy} isLoading={editor.isSaving} onClick={editor.save} />
          <Button
            label={t('requestRouting.publish')} isDisabled={isUnsaved || hasUnread || editor.isBusy || editor.saved.version === 0} isLoading={editor.isPublishing}
            onClick={() => setIsAsking(true)}
          />
          <Link href={ROUTING_PREVIEW_ADDRESS}>{t('requestRouting.preview')}</Link>
        </>
      )}
    >
      <UnsavedChanges isUnsaved={isUnsaved || editor.isSaving} />
      <AlertDialog
        isOpen={isAsking}
        onOpenChange={setIsAsking}
        title={t('requestRouting.publish')}
        description={t('requestRouting.publishQuestion')}
        actionLabel={t('requestRouting.publish')}
        cancelLabel={t('common.cancel')}
        onAction={() => {
          setIsAsking(false);
          editor.publish();
        }}
      />
      {!editor.theirs && <ProblemBanner error={editor.error} />}
      <Unconfirmed error={editor.error} canRepeat />
      <ProblemBanner error={names.error} />
      {editor.isSaved && <Done text={t('requestRouting.saved')} />}
      {editor.isPublished && <Done text={t('requestRouting.published', { number: editor.saved.publishedNumber })} />}
      {editor.theirs && (
        <RuleConflictDialog
          mine={rules}
          theirs={editor.theirs.rules}
          isSaving={editor.isSaving}
          error={editor.error}
          onOverwrite={editor.overwrite}
          onTakeTheirs={editor.takeTheirs}
          onClose={editor.keepEditing}
        />
      )}
      <Contradiction rules={rules.filter(({ id }) => contradiction.includes(id))} onChoose={go} />
      <Text type="supporting" color="secondary">{t(isUnsaved ? 'requestRouting.saveFirst' : 'requestRouting.help')}</Text>
      <UnreadEntries value={report}>
        <Grid columns={{ minWidth: COLUMN_WIDTH, max: 2 }} gap={6} align="start">
          <RuleList
            rules={rules} chosen={chosen?.id ?? null} faulty={faulty} addVisit={place.isAdding ? place.visit : 0}
            onChange={change} onChoose={go}
          />
          {chosen ? (
            <RuleEditor
              key={chosen.id}
              rule={chosen}
              names={names}
              faults={faults[chosen.id] ?? {}}
              visit={place.visit}
              onChange={(next) => change(rules.map((rule) => (rule.id === next.id ? next : rule)))}
              onRemove={() => {
                const before = rules[rules.indexOf(chosen) - 1];
                change(rules.filter(({ id }) => id !== chosen.id));
                go(before?.id ?? null, !before);
              }}
            />
          ) : <EmptyState title={t('requestRouting.choose')} />}
        </Grid>
      </UnreadEntries>
      <VStack><Versions /></VStack>
    </Page>
  );
}
