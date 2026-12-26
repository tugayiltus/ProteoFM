import { Button } from '@astryxdesign/core/Button';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { ToggleButton } from '@astryxdesign/core/ToggleButton';
import { useEffect, useId, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Choices } from './Choices';
import type { Mark, MarkPart } from './marks';
import type { Point } from './points';
import { useMarkTexts } from './useMarkTexts';

/** How far one press of a key moves a mark, as a part of the photo. */
const STEP = 0.02;
const DIRECTIONS = [
  { name: 'left', key: 'ArrowLeft', by: { x: -STEP, y: 0 } },
  { name: 'right', key: 'ArrowRight', by: { x: STEP, y: 0 } },
  { name: 'up', key: 'ArrowUp', by: { x: 0, y: -STEP } },
  { name: 'down', key: 'ArrowDown', by: { x: 0, y: STEP } },
] as const;
const PARTS = ['whole', 'from', 'to'] as const satisfies readonly MarkPart[];

interface Props {
  marks: readonly Mark[];
  chosen: number | null;
  /** The mark that takes the focus when it appears. */
  placed: number | null;
  onChoose: (id: number | null) => void;
  /** Movements with the same name count as one step for undoing. */
  onMove: (id: number, part: MarkPart, by: Point, stepName: string) => void;
  onRemove: (mark: Mark) => void;
}

/** All marks in words. Here a person without a pointer moves and deletes them. */
export function MarkList({ marks, chosen, placed, onChoose, onMove, onRemove }: Props) {
  const { t } = useTranslation();
  const { nameOf, describe } = useMarkTexts();
  const titleId = useId();
  return (
    <VStack gap={2} role="group" aria-labelledby={titleId}>
      <Text id={titleId} weight="bold">{t('evidence.marks')}</Text>
      {marks.length === 0 && <Text color="secondary">{t('evidence.none')}</Text>}
      {marks.length > 0 && (
        <List>
          {marks.map((mark, index) => {
            const name = nameOf(mark, index);
            return (
              <ListItem
                key={mark.id}
                label={name}
                description={(
                  <MarkControls
                    mark={mark}
                    name={name}
                    description={describe(mark)}
                    isChosen={mark.id === chosen}
                    takesFocus={mark.id === placed}
                    onChoose={(isChosen) => onChoose(isChosen ? mark.id : null)}
                    onMove={(part, by) => onMove(mark.id, part, by, `${mark.id} ${part}`)}
                    onRemove={() => onRemove(mark)}
                  />
                )}
              />
            );
          })}
        </List>
      )}
    </VStack>
  );
}

interface ControlProps {
  mark: Mark;
  name: string;
  description: string;
  isChosen: boolean;
  takesFocus: boolean;
  onChoose: (isChosen: boolean) => void;
  onMove: (part: MarkPart, by: Point) => void;
  onRemove: () => void;
}

function MarkControls({ mark, name, description, isChosen, takesFocus, onChoose, onMove, onRemove }: ControlProps) {
  const { t } = useTranslation();
  const helpId = useId();
  const [part, setPart] = useState<MarkPart>('whole');
  const moveButton = useRef<HTMLButtonElement>(null);
  useEffect(() => {
    if (takesFocus) {
      moveButton.current?.focus();
    }
  }, [takesFocus]);
  const nameAction = (action: string) => t('evidence.actionOn', { action, name });
  return (
    <VStack
      gap={2}
      // The list writes its descriptions in a pale color, too pale for the background of a pressed button.
      style={{ color: 'var(--color-text-primary)' }}
      onKeyDown={(event) => {
        const direction = DIRECTIONS.find(({ key }) => key === event.key);
        if (isChosen && direction) {
          // Otherwise the page scrolls away under the photo.
          event.preventDefault();
          onMove(part, direction.by);
        }
      }}
    >
      <Text style={{ overflowWrap: 'anywhere' }}>{description}</Text>
      <HStack gap={2} wrap="wrap">
        <ToggleButton
          ref={moveButton}
          label={nameAction(t('evidence.move'))}
          isPressed={isChosen}
          onPressedChange={onChoose}
          aria-describedby={isChosen ? helpId : undefined}
        >
          {t('evidence.move')}
        </ToggleButton>
        <Button label={nameAction(t('evidence.delete'))} onClick={onRemove}>{t('evidence.delete')}</Button>
      </HStack>
      {isChosen && (
        <VStack gap={2}>
          {mark.kind !== 'text' && (
            <Choices
              label={t('evidence.part')}
              value={part}
              onChange={setPart}
              options={PARTS.map((value) => ({ value, label: t(`evidence.parts.${value}`) }))}
            />
          )}
          <Text id={helpId} color="secondary">{t('evidence.directionsHelp')}</Text>
          <HStack gap={2} wrap="wrap" role="group" aria-label={nameAction(t('evidence.move'))}>
            {DIRECTIONS.map(({ name: direction, by }) => (
              <Button key={direction} label={t(`evidence.directions.${direction}`)} onClick={() => onMove(part, by)} />
            ))}
          </HStack>
        </VStack>
      )}
    </VStack>
  );
}
