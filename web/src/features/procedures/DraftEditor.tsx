import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Grid } from '@astryxdesign/core/Grid';
import { Link } from '@astryxdesign/core/Link';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useMediaQuery } from '@astryxdesign/core/hooks';
import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { keptWork, type WorkName } from '../../keptWork';
import { Done } from '../../shell/Done';
import { Page } from '../../shell/Page';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { Unconfirmed } from '../../shell/Unconfirmed';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { UnreadEntries, useUnreadEntries } from '../../shell/unreadEntries';
import { FieldSource } from '../manuals/FieldSource';
import { ManualReview } from '../manuals/ManualReview';
import { useManualSources } from '../manuals/manualSources';
import { AttachmentsGroup } from './AttachmentsGroup';
import { ClosedNote, type Closed } from './ClosedNote';
import { ConflictDialog } from './ConflictDialog';
import { DraftPreview } from './DraftPreview';
import { FaultList } from './FaultList';
import { FieldPanel } from './FieldPanel';
import { LastControlChoice } from './LastControlChoice';
import { SectionList } from './SectionList';
import { SectionPanel } from './SectionPanel';
import { StepDialog } from './StepDialog';
import { changeField, changeSection, type Definition } from './definition';
import { useProcedureFiles } from './procedureFiles';
import { previewAddress, procedureAddress, type ProcedureDraft, type ProcedureItem } from './procedures';
import { useDraftEditor } from './useDraftEditor';
import { useFreshFaults } from './useFreshFaults';

/** The narrowest column of the editor, in pixels. On a phone the field stands below the list. */
const COLUMN_WIDTH = 320;

/** From here on the list and the preview stand side by side beside the menu. */
const WIDE_SCREEN = '(min-width: 64rem)';

/** What is open in the editor. The number grows with every choice, so that the same place can take the focus again. */
interface Place {
  sectionId: string | null;
  fieldId: string | null;
  /** Set when the focus goes to the button that adds a section or a field, because no entry stands before a removed one. */
  add: 'section' | 'field' | null;
  visit: number;
}

const placeOf = ({ sections }: Definition, { sectionId, fieldId }: Place) => {
  const section = sections.find(({ id, fields }) => (fieldId ? fields.some((field) => field.id === fieldId) : id === sectionId))
    ?? sections.find(({ id }) => id === sectionId) ?? sections[0];
  return { section, field: section?.fields.find(({ id }) => id === fieldId) };
};

interface Props {
  procedure: ProcedureItem;
  /** The saved draft that the changes start from. */
  draft: ProcedureDraft;
  /** Unsaved changes of an earlier visit that the person wants back. */
  restored: Definition | null;
  /** Where unsaved changes are kept in this tab. */
  name: WorkName;
  closed: Closed | null;
}

export function DraftEditor({ procedure, draft, restored, name, closed }: Props) {
  const { t } = useTranslation();
  const navigate = useNavigate();
  const editor = useDraftEditor(procedure.id, draft, restored, name);
  const { hasUnread, report } = useUnreadEntries();
  const { definition, saved, change, isUnsaved } = editor;
  const files = useProcedureFiles(procedure.id);
  useFreshFaults(files.data, saved.faults, isUnsaved, editor.readAgain);
  const [place, setPlace] = useState<Place>({ sectionId: null, fieldId: null, add: null, visit: 0 });
  // Counts the questions, so that publishing can be asked for again after a refusal. Zero means that nobody asks.
  const [publishing, setPublishing] = useState(0);
  const sources = useManualSources(procedure.id);
  const [reviewVisit, setReviewVisit] = useState(0);
  const toReview = () => setReviewVisit((last) => last + 1);
  const askToPublish = () => setPublishing((last) => last + 1);
  const { section, field } = placeOf(definition, place);
  const go = (sectionId: string | null, fieldId: string | null, add: Place['add'] = null) => (
    setPlace(({ visit }) => ({ sectionId, fieldId, add, visit: visit + 1 }))
  );
  const visitOf = (add: Place['add']) => (place.add === add ? place.visit : 0);
  const canPublish = !closed && !isUnsaved && !hasUnread && !editor.isSaving && saved.faults.length === 0;
  // The server tries out what is saved. On a narrow screen the preview would stand below the list, so it stays a page of its own.
  const hasPreview = useMediaQuery(WIDE_SCREEN) && !closed && !isUnsaved && saved.faults.length === 0;
  return (
    <Page
      title={t('procedures.editTitle', { name: procedure.title })}
      actions={(
        <>
          <Button label={t('common.save')} variant="primary" isDisabled={!isUnsaved || hasUnread || closed !== null} isLoading={editor.isSaving} onClick={editor.save} />
          <Button label={t('procedures.step.publish.action')} isDisabled={!canPublish} onClick={sources.data?.needsReview ? toReview : askToPublish} />
          <Link href={procedureAddress(procedure.id)}>{t('procedures.toProcedure')}</Link>
        </>
      )}
    >
      <UnsavedChanges isUnsaved={isUnsaved || editor.isSaving} onLeave={() => { keptWork.forget(name); }} />
      {closed && <ClosedNote closed={closed} procedureId={procedure.id} />}
      <ProblemBanner error={editor.error} />
      <Unconfirmed error={editor.error} />
      {editor.isSaved && <Done text={t('procedures.draftSaved')} />}
      {editor.isNotKept && (
        <Banner role="status" status="warning" container="card" title={t('procedures.notKept.title')} description={t('procedures.notKept.text')} />
      )}
      {editor.isReplaced && <Banner role="status" status="warning" container="card" title={t('procedures.draftChanged')} />}
      {publishing > 0 && (
        <StepDialog
          key={publishing}
          step="publish"
          procedure={{ id: procedure.id, title: procedure.title, version: saved.version }}
          onDone={() => void navigate(procedureAddress(procedure.id))}
          onConflict={editor.readAgain}
          onReview={toReview}
          onClose={() => setPublishing(0)}
        />
      )}
      {editor.differences && (
        <ConflictDialog
          differences={editor.differences}
          isSaving={editor.isSaving}
          error={editor.error}
          onOverwrite={editor.overwrite}
          onTakeTheirs={editor.takeTheirs}
          onClose={editor.keepEditing}
        />
      )}
      <Text type="supporting" color="secondary">
        {isUnsaved ? t('procedures.saveFirst') : t('procedures.editorHelp')}
      </Text>
      {!isUnsaved && saved.faults.length === 0 && <Link href={previewAddress(procedure.id)}>{t('procedures.previewDraft')}</Link>}
      {!closed && <ProblemBanner error={sources.error} />}
      {sources.data && !closed && (
        <ManualReview
          procedureId={procedure.id}
          sources={sources.data}
          version={saved.version}
          obstacle={isUnsaved || hasUnread || editor.isSaving ? t('manualSteps.review.saveFirst') : null}
          visit={reviewVisit}
          hasField={(id) => definition.sections.some(({ fields }) => fields.some((one) => one.id === id))}
          onChoose={(id) => go(null, id)}
          onConflict={editor.readAgain}
        />
      )}
      <FaultList definition={definition} faults={saved.faults} isUnsaved={isUnsaved} onChoose={go} />
      <UnreadEntries value={report}>
        <Grid columns={{ minWidth: COLUMN_WIDTH, max: 2 }} gap={6} align="start">
          <VStack gap={6}>
            <SectionList
              definition={definition}
              chosen={section?.id ?? null}
              faults={saved.faults}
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
                faults={saved.faults}
                visit={place.fieldId ? 0 : visitOf(null)}
                addVisit={visitOf('field')}
                onChange={(next) => change(changeSection(definition, next))}
                onChoose={(id) => go(section.id, id)}
                onRemove={() => {
                  const before = definition.sections[definition.sections.indexOf(section) - 1];
                  change({ ...definition, sections: definition.sections.filter(({ id }) => id !== section.id) });
                  go(before?.id ?? null, null, before ? null : 'section');
                }}
              />
            )}
          </VStack>
          {section && field && (
            <FieldPanel
              key={field.id}
              field={field}
              section={section}
              definition={definition}
              faults={saved.faults.filter(({ fieldId }) => fieldId === field.id)}
              files={files.data}
              visit={place.visit}
              source={<FieldSource sources={sources.data} fieldId={field.id} />}
              onChange={(next) => change(changeField(definition, next, section.id))}
              onMove={(sectionId) => change(changeField(definition, field, sectionId))}
              onRemove={() => {
                const before = section.fields[section.fields.indexOf(field) - 1];
                change(changeSection(definition, { ...section, fields: section.fields.filter(({ id }) => id !== field.id) }));
                go(section.id, before?.id ?? null, before ? null : 'field');
              }}
            />
          )}
          {section && !field && (hasPreview && files.data
            ? <DraftPreview procedure={procedure} draft={saved} files={files.data} />
            : <EmptyState title={t(section.fields.length > 0 ? 'procedures.chooseField' : 'procedures.noFields')} />
          )}
        </Grid>
      </UnreadEntries>
      <LastControlChoice
        value={definition.lastControlProcedureId ?? null}
        onChange={(lastControlProcedureId) => change({ ...definition, lastControlProcedureId })}
      />
      <AttachmentsGroup id={procedure.id} files={files.data} error={files.error} definition={definition} canChange={!closed} />
    </Page>
  );
}
