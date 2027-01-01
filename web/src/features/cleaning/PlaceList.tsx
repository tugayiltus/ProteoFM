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
import { MAX_PLACES, type PlaceDraft, type PlaceFault, type PlaceTexts } from './places';

const FIELD_TEXTS = {
  locationId: 'assets.location', procedureId: 'workProcedure.title', hint: 'cleaningPrograms.hint',
} as const;

interface Props {
  texts: PlaceTexts;
  drafts: PlaceDraft[];
  faults: readonly PlaceFault[];
  /** The stops whose place does not belong to the area of the round any more. */
  outside?: ReadonlySet<string>;
  status: ReturnType<Form<string>['field']>['status'];
  /** Without the area of the round there are no places to choose from. */
  canAdd: boolean;
  /** Grows when a place was removed, so that the focus goes to the button that adds one. */
  addVisit: number;
  onChange: (drafts: PlaceDraft[]) => void;
  onRemove: (id: string) => void;
  /** Opens a place, or a new one. */
  onOpen: (id: string | null) => void;
}

/** The stops of a round in their order. A handle moves them by dragging, and by keyboard with words for a screen reader. */
export function PlaceList({ texts, drafts, faults, outside, status, canAdd, addVisit, onChange, onRemove, onOpen }: Props) {
  const { t } = useTranslation();
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  const isWrong = status !== undefined || faults.length > 0;
  const reorderable = createReorderable({
    onReorder: ({ key, to }) => onChange(move(drafts, key, to)),
    // At the end of the row it would stand too close to the button that removes the place.
    handle: { placement: 'start' },
  });
  const fieldTexts = { ...FIELD_TEXTS, assigneeId: texts.person };
  const nameOf = ({ place }: PlaceDraft) => place.label;
  return (
    <SettingsGroup title={t('cleaningRounds.places')} help={t(texts.help)}>
      <VStack gap={3} {...(isWrong && { 'data-invalid': true })}>
        {drafts.length > 0 && (
          <List aria-label={t('cleaningRounds.places')} hasDividers reorderable={reorderable}>
            {drafts.map((draft, index) => (
              <ListItem
                key={draft.id}
                itemKey={draft.id}
                label={<Text>{`${index + 1}. ${nameOf(draft)}`}</Text>}
                onClick={() => onOpen(draft.id)}
                description={(
                  <VStack gap={0}>
                    <Text type="supporting">{`${draft.procedure.label} · ${draft.person.label}`}</Text>
                    {outside?.has(draft.id) && <FieldStatus type="warning" variant="detached" message={t('cleaningPrograms.outsideZone')} />}
                    {faults.filter((one) => one.index === index).map(({ field, code }) => (
                      <FieldStatus
                        key={field}
                        type="error"
                        variant="detached"
                        message={`${t(fieldTexts[field])}: ${t(`fieldError.${isFieldError(code) ? code : 'invalid'}`)}`}
                      />
                    ))}
                  </VStack>
                )}
                endContent={(
                  <Button
                    label={t('cleaningPrograms.removePlace', { number: index + 1, name: nameOf(draft) })}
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
        {!canAdd && <Text color="secondary">{t(texts.first)}</Text>}
        <HStack>
          <Button
            ref={addButton}
            label={t('cleaningPrograms.addPlace')}
            isDisabled={!canAdd || drafts.length >= MAX_PLACES}
            onClick={() => onOpen(null)}
          />
        </HStack>
      </VStack>
    </SettingsGroup>
  );
}
