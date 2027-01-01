import { createReorderable } from '@astryxdesign/core';
import { Button } from '@astryxdesign/core/Button';
import { FieldStatus } from '@astryxdesign/core/FieldStatus';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { SettingsGroup } from '../../shell/SettingsGroup';
import { isFieldError, type Form } from '../../shell/useForm';
import { move } from '../procedures/definition';
import { useFocusOnVisit } from '../procedures/useFocusOnVisit';
import { MAX_CHECKPOINTS, type CheckpointDraft, type CheckpointFault } from './checkpoints';

const FIELD_TEXTS = {
  locationId: 'assets.location', assetId: 'requests.asset', procedureId: 'workProcedure.title', assigneeId: 'inspections.filledBy', hint: 'inspectionPrograms.hint',
} as const;

interface Props {
  drafts: CheckpointDraft[];
  faults: readonly CheckpointFault[];
  status: ReturnType<Form<string>['field']>['status'];
  /** Without a site there are no places and no people to choose from. */
  canAdd: boolean;
  /** Grows when a checkpoint was removed, so that the focus goes to the button that adds one. */
  addVisit: number;
  onChange: (drafts: CheckpointDraft[]) => void;
  onRemove: (id: string) => void;
  /** Opens a checkpoint, or a new one. */
  onOpen: (id: string | null) => void;
}

/** The stops of a round in their order. A handle moves them by dragging, and by keyboard with words for a screen reader. */
export function CheckpointList({ drafts, faults, status, canAdd, addVisit, onChange, onRemove, onOpen }: Props) {
  const { t } = useTranslation();
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  const isWrong = status !== undefined || faults.length > 0;
  const reorderable = createReorderable({
    onReorder: ({ key, to }) => onChange(move(drafts, key, to)),
    // At the end of the row it would stand too close to the button that removes the checkpoint.
    handle: { placement: 'start' },
  });
  const nameOf = ({ place, asset }: CheckpointDraft) => asset?.label ?? place?.label ?? t('assets.inSite');
  return (
    <SettingsGroup title={t('inspectionRounds.checkpoints')} help={t('inspectionPrograms.checkpointsHelp')}>
      <VStack gap={3} {...(isWrong && { 'data-invalid': true })}>
        {drafts.length > 0 && (
          <List aria-label={t('inspectionRounds.checkpoints')} hasDividers reorderable={reorderable}>
            {drafts.map((draft, index) => (
              <ListItem
                key={draft.id}
                itemKey={draft.id}
                label={<Text>{`${index + 1}. ${nameOf(draft)}`}</Text>}
                onClick={() => onOpen(draft.id)}
                description={(
                  <VStack gap={0}>
                    <Text type="supporting">{`${draft.procedure.label} · ${draft.person.label}`}</Text>
                    {faults.filter((one) => one.index === index).map(({ field, code }) => (
                      <FieldStatus
                        key={field}
                        type="error"
                        variant="detached"
                        message={`${t(FIELD_TEXTS[field])}: ${t(`fieldError.${isFieldError(code) ? code : 'invalid'}`)}`}
                      />
                    ))}
                  </VStack>
                )}
                endContent={(
                  <Button
                    label={t('inspectionPrograms.removeCheckpoint', { number: index + 1, name: nameOf(draft) })}
                    size="sm"
                    onClick={() => onRemove(draft.id)}
                  >
                    {t('common.remove')}
                  </Button>
                )}
              />
            ))}
          </List>
        )}
        {status && <FieldStatus {...status} variant="detached" />}
        {!canAdd && <Text color="secondary">{t('inspectionPrograms.siteFirst')}</Text>}
        <HStack>
          <Button
            ref={addButton}
            label={t('inspectionPrograms.addCheckpoint')}
            isDisabled={!canAdd || drafts.length >= MAX_CHECKPOINTS}
            onClick={() => onOpen(null)}
          />
        </HStack>
      </VStack>
    </SettingsGroup>
  );
}
