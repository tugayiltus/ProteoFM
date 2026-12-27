import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Link } from '@astryxdesign/core/Link';
import { Spinner } from '@astryxdesign/core/Spinner';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate, useParams } from 'react-router';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { UnreadEntries, useUnreadEntries } from '../../shell/unreadEntries';
import { ConflictDialog } from './ConflictDialog';
import { FieldPanel } from './FieldPanel';
import { SectionList, SectionPanel } from './SectionPanel';
import { StepDialog } from './StepDialog';
import { previewAddress, serviceAddress, useDraft, useService, type ServiceDraft, type ServiceItem } from './catalog';
import { faultsOf } from './draftFaults';
import { FaultList } from './faults';
import { changeField, changeSection } from './form';
import { useDraftEditor } from './useDraftEditor';

/** The narrowest column of the editor, in pixels. On a phone the field stands below the list. */
const COLUMN_WIDTH = 280;

/** What is open in the editor. The number grows with every choice, so that the same place can take the focus again. */
interface Place {
  sectionId: string | null;
  fieldId: string | null;
  /** Set when the focus goes to the button that adds a part, because no entry stands before a removed one. */
  add: 'section' | 'field' | null;
  visit: number;
}

/** Writes the draft of a service. */
export default function DraftPage() {
  const { t } = useTranslation();
  const { id = '' } = useParams();
  const service = useService(id);
  // Once it is open, the editor stays: closing it would throw away what is not saved.
  const [start, setStart] = useState<ServiceDraft | null>(null);
  const draft = useDraft(id, !start);
  // A draft from an earlier visit can be old. Only a fresh one is the start.
  if (!start && draft.isSuccess && draft.isFetchedAfterMount && !draft.isFetching) {
    setStart(draft.data);
  }

  if (service.data && start) {
    return <DraftEditor service={service.data} draft={start} />;
  }

  const error = service.error ?? draft.error;
  return (
    <Page title={t('requestCatalog.editDraft')}>
      <ProblemBanner error={error} />
      {!error && <Spinner label={t('common.loading')} />}
    </Page>
  );
}

function DraftEditor({ service, draft }: { service: ServiceItem; draft: ServiceDraft }) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const editor = useDraftEditor(service.id, draft);
  const { hasUnread, report } = useUnreadEntries();
  const { definition, saved, change, isUnsaved } = editor;
  const [place, setPlace] = useState<Place>({ sectionId: null, fieldId: null, add: null, visit: 0 });
  // Counts the questions, so that publishing can be asked for again after a refusal. Zero means that nobody asks.
  const [publishing, setPublishing] = useState(0);
  const { sections } = definition;
  const section = sections.find(({ id, fields }) => (place.fieldId ? fields.some((field) => field.id === place.fieldId) : id === place.sectionId))
    ?? sections.find(({ id }) => id === place.sectionId) ?? sections[0];
  const field = section?.fields.find(({ id }) => id === place.fieldId);
  const go = (sectionId: string | null, fieldId: string | null, add: Place['add'] = null) => (
    setPlace(({ visit }) => ({ sectionId, fieldId, add, visit: visit + 1 }))
  );
  const visitOf = (add: Place['add']) => (place.add === add ? place.visit : 0);
  const faults = faultsOf(saved);
  const isReady = !isUnsaved && !editor.isSaving && faults.length === 0;
  return (
    <Page
      title={t('requestCatalog.editTitle', { name: service.title })}
      actions={(
        <>
          <Button
            label={t('common.save')} variant="primary" isDisabled={!isUnsaved || hasUnread || !service.isActive} isLoading={editor.isSaving}
            onClick={editor.save}
          />
          <Button label={t('requestCatalog.step.publish.action')} isDisabled={!isReady || hasUnread || !service.isActive} onClick={() => setPublishing((last) => last + 1)} />
          <Link href={serviceAddress(service.id)}>{t('requestCatalog.toService')}</Link>
        </>
      )}
    >
      <UnsavedChanges isUnsaved={isUnsaved || editor.isSaving} />
      {!service.isActive && <Banner status="warning" container="card" title={t('requestCatalog.isArchived')} />}
      {!editor.theirs && <ProblemBanner error={editor.error} />}
      <Unconfirmed error={editor.error} canRepeat />
      {editor.isSaved && <Done text={t('requestCatalog.draftSaved')} />}
      {publishing > 0 && (
        <StepDialog
          key={publishing}
          step="publish"
          service={{ id: service.id, title: service.title, version: saved.version }}
          onDone={() => void navigate(serviceAddress(service.id))}
          onConflict={editor.readAgain}
          onClose={() => setPublishing(0)}
        />
      )}
      {editor.theirs && (
        <ConflictDialog
          mine={definition}
          theirs={editor.theirs.definition}
          isSaving={editor.isSaving}
          error={editor.error}
          onOverwrite={editor.overwrite}
          onTakeTheirs={editor.takeTheirs}
          onClose={editor.keepEditing}
        />
      )}
      <Text type="supporting" color="secondary">{t(isUnsaved ? 'requestCatalog.saveFirst' : 'requestCatalog.editorHelp')}</Text>
      {isReady && <Link href={previewAddress(service.id)}>{t('requestCatalog.previewDraft')}</Link>}
      <FaultList definition={definition} faults={faults} isUnsaved={isUnsaved} onChoose={go} />
      <UnreadEntries value={report}>
        <Grid columns={{ minWidth: COLUMN_WIDTH, max: 2 }} gap={6} align="start">
          <VStack gap={6}>
            <SectionList
              definition={definition}
              chosen={section?.id ?? null}
              faults={faults}
              addVisit={visitOf('section')}
              onChange={change}
              onChoose={(id) => go(id, null)}
            />
            {section && (
              <SectionPanel
                key={section.id}
                section={section}
                definition={definition}
                chosen={field?.id ?? null}
                faults={faults}
                visit={place.fieldId ? 0 : visitOf(null)}
                addVisit={visitOf('field')}
                onChange={(next) => change(changeSection(definition, next))}
                onChoose={(id) => go(section.id, id)}
                onRemove={() => {
                  const before = sections[sections.indexOf(section) - 1];
                  change({ ...definition, sections: sections.filter(({ id }) => id !== section.id) });
                  go(before?.id ?? null, null, before ? null : 'section');
                }}
              />
            )}
          </VStack>
          {section && field && (
            <FieldPanel
              key={field.id}
              field={field}
              sectionId={section.id}
              definition={definition}
              faults={faults.filter(({ fieldId }) => fieldId === field.id)}
              visit={place.visit}
              onChange={(next) => change(changeField(definition, next, section.id))}
              onMove={(sectionId) => change(changeField(definition, field, sectionId))}
              onRemove={() => {
                const before = section.fields[section.fields.indexOf(field) - 1];
                change(changeSection(definition, { ...section, fields: section.fields.filter(({ id }) => id !== field.id) }));
                go(section.id, before?.id ?? null, before ? null : 'field');
              }}
            />
          )}
          {section && !field && <EmptyState title={t(section.fields.length > 0 ? 'requestCatalog.chooseField' : 'requestCatalog.noFields')} />}
        </Grid>
      </UnreadEntries>
    </Page>
  );
}
