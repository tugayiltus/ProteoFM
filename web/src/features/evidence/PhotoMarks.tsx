import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useAnnounce } from '@astryxdesign/core/hooks';
import { useEffect, useId, useRef, useState, type PointerEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Choices } from './Choices';
import { MarkList } from './MarkList';
import { MarkShape } from './MarkShape';
import {
  COLORS, MARK_COLORS, MIDDLE, MIDDLE_LINE, MOST_LETTERS, anchorOf, isLongEnough, moved, newLine, newText, nextId, wordsOf,
  type Mark, type MarkColor, type MarkKind, type MarkPart,
} from './marks';
import { openPhoto, type OpenedPhoto } from './pictures';
import { placeIn, type Point } from './points';
import { begin, change, redo, undo, type Steps } from './steps';
import { useMarkTexts } from './useMarkTexts';

type Tool = 'look' | MarkKind;

const TOOLS = ['look', 'arrow', 'line', 'text'] as const satisfies readonly Tool[];
/** A photo in portrait leaves room above and below, where a finger scrolls the page. */
const MOST_HEIGHT = '70svh';
const SWATCH = 16;
/** A smaller movement comes from a finger that does not lie still. */
const SLIP = 0.005;

/** What happens between touching and leaving the photo. */
interface Gesture {
  pointer: number;
  from: Point;
  to: Point;
  /** The mark that moves. Without it a new one is drawn. */
  grabbed?: { id: number; part: MarkPart };
}

interface Props {
  /** The original. It is only read. For another photo give the component another `key`. */
  photo: Blob;
  name: string;
  initialMarks?: readonly Mark[];
  /** Gets all marks after each change. `pictureWithMarks` makes a file of them. */
  onChange: (marks: readonly Mark[]) => void;
}

const NO_MARKS: readonly Mark[] = [];

/** Shows a photo and lets a person put arrows, lines and short texts on it. The marks are data; the photo stays as it is. */
export function PhotoMarks({ photo, name, initialMarks = NO_MARKS, onChange }: Props) {
  const { t } = useTranslation();
  const [opened, setOpened] = useState<OpenedPhoto | 'unreadable'>();
  useEffect(() => {
    let isWanted = true;
    openPhoto(photo).then(
      (next) => { if (isWanted) setOpened(next); },
      (error: unknown) => {
        console.error('The photo cannot be opened.', error);
        if (isWanted) setOpened('unreadable');
      },
    );
    return () => { isWanted = false; };
  }, [photo]);

  if (opened === undefined) {
    return <Spinner label={t('common.loading')} />;
  }

  return opened === 'unreadable'
    ? <Banner status="error" container="card" title={t('evidence.unreadable')} />
    : <Editor opened={opened} name={name} initialMarks={initialMarks} onChange={onChange} />;
}

type EditorProps = Required<Omit<Props, 'photo'>> & { opened: OpenedPhoto };

function Editor({ opened, name, initialMarks, onChange }: EditorProps) {
  const { t } = useTranslation();
  const { nameOf, placeOf } = useMarkTexts();
  const announce = useAnnounce();
  const helpId = useId();
  const [steps, setSteps] = useState(() => begin(initialMarks));
  const [tool, setTool] = useState<Tool>('look');
  const [color, setColor] = useState<MarkColor>('red');
  const [words, setWords] = useState('');
  const [areWordsMissing, setAreWordsMissing] = useState(false);
  const [chosen, setChosen] = useState<number | null>(null);
  /** The mark that a button has added. It takes the focus, so that the arrow keys move it at once. */
  const [placed, setPlaced] = useState<number | null>(null);
  const [gesture, setGesture] = useState<Gesture | null>(null);
  const surface = useRef<SVGSVGElement>(null);
  const undoButton = useRef<HTMLButtonElement>(null);
  const marks = steps.now;

  const go = (next: Steps<readonly Mark[]>) => {
    if (next !== steps) {
      setSteps(next);
      onChange(next.now);
    }
  };

  const add = (mark: Mark) => {
    go(change(steps, [...marks, mark]));
    setChosen(mark.id);
    announce(t('evidence.added', { name: nameOf(mark, marks.length) }));
  };

  const addLine = (kind: 'arrow' | 'line', from: Point, to: Point) => add(newLine(nextId(marks), kind, color, from, to));

  const addText = (at: Point) => {
    const isMissing = wordsOf(words) === '';
    setAreWordsMissing(isMissing);
    if (!isMissing) {
      add(newText(nextId(marks), color, at, words, opened));
      setWords('');
    }
  };

  const move = (id: number, part: MarkPart, by: Point, stepName?: string) => {
    const before = marks.find((mark) => mark.id === id);
    if (!before) {
      return;
    }

    const after = moved(before, part, by, opened);
    const [was, is] = [anchorOf(before, part), anchorOf(after, part)];
    // A tap that only chooses a mark, or a step against the edge, changes nothing that could be undone.
    if (Math.hypot(is.x - was.x, is.y - was.y) >= SLIP) {
      go(change(steps, marks.map((mark) => (mark === before ? after : mark)), stepName));
    }

    announce(placeOf(after, part));
  };

  const remove = (mark: Mark) => {
    announce(t('evidence.removed', { name: nameOf(mark, marks.indexOf(mark)) }));
    go(change(steps, marks.filter((other) => other !== mark)));
    setChosen(null);
    // The button that was pressed goes away. From here the person can take the deletion back.
    undoButton.current?.focus();
  };

  const start = (event: PointerEvent, grabbed?: Gesture['grabbed']) => {
    const frame = surface.current;
    // A second finger zooms or scrolls the page, so what the first one began does not count.
    if (!frame || !event.isPrimary || event.button !== 0) {
      setGesture(null);
      return;
    }

    frame.setPointerCapture(event.pointerId);
    const at = placeIn(frame.getBoundingClientRect(), event);
    setGesture({ pointer: event.pointerId, from: at, to: at, ...(grabbed && { grabbed }) });
  };

  const isOf = (event: PointerEvent) => gesture?.pointer === event.pointerId;

  const finish = (event: PointerEvent<SVGSVGElement>) => {
    if (!gesture || !isOf(event)) {
      return;
    }

    setGesture(null);
    const { from, grabbed } = gesture;
    const to = placeIn(event.currentTarget.getBoundingClientRect(), event);
    if (grabbed) {
      move(grabbed.id, grabbed.part, { x: to.x - from.x, y: to.y - from.y });
    } else if (tool === 'text') {
      addText(to);
    } else if (tool !== 'look' && isLongEnough(from, to)) {
      addLine(tool, from, to);
    }
  };

  const placeInMiddle = () => {
    setPlaced(nextId(marks));
    if (tool === 'text') {
      addText(MIDDLE);
    } else if (tool !== 'look') {
      addLine(tool, MIDDLE_LINE.from, MIDDLE_LINE.to);
    }
  };

  const goBack = (next: Steps<readonly Mark[]>, text: string) => {
    setPlaced(null);
    go(next);
    announce(text);
  };

  /** The marks as they are at this moment, also in the middle of a movement. */
  const shown = (): readonly Mark[] => {
    if (!gesture) {
      return marks;
    }

    const { from, to, grabbed } = gesture;
    if (grabbed) {
      const by = { x: to.x - from.x, y: to.y - from.y };
      return marks.map((mark) => (mark.id === grabbed.id ? moved(mark, grabbed.part, by, opened) : mark));
    }

    return (tool === 'arrow' || tool === 'line') && isLongEnough(from, to)
      ? [...marks, newLine(nextId(marks), tool, color, from, to)]
      : marks;
  };

  const isDrawing = tool === 'arrow' || tool === 'line';
  return (
    <VStack gap={4}>
      <Text color="secondary">{t('evidence.original')}</Text>
      <Choices
        label={t('evidence.tool')}
        value={tool}
        onChange={(next) => { setTool(next); setAreWordsMissing(false); }}
        options={TOOLS.map((value) => ({ value, label: t(`evidence.tools.${value}`) }))}
      />
      {tool !== 'look' && (
        <Choices
          label={t('evidence.color')}
          value={color}
          onChange={setColor}
          options={MARK_COLORS.map((value) => ({ value, label: t(`evidence.colors.${value}`), icon: <Swatch color={value} /> }))}
        />
      )}
      {tool === 'text' && (
        <TextInput
          label={t('evidence.words')}
          description={t('evidence.wordsHelp', { most: MOST_LETTERS })}
          value={words}
          onChange={(next) => { setWords([...next].slice(0, MOST_LETTERS).join('')); setAreWordsMissing(false); }}
          {...(areWordsMissing && { status: { type: 'error', message: t('evidence.wordsMissing') } })}
        />
      )}
      <Text id={helpId}>{t(`evidence.help.${tool}`)}</Text>
      <HStack gap={2} wrap="wrap">
        {tool !== 'look' && <Button label={t('evidence.place')} aria-describedby={helpId} onClick={placeInMiddle} />}
        <Button
          ref={undoButton}
          label={t('evidence.undo')}
          isDisabled={steps.past.length === 0}
          onClick={() => goBack(undo(steps), t('evidence.undone'))}
        />
        <Button label={t('evidence.redo')} isDisabled={steps.next.length === 0} onClick={() => goBack(redo(steps), t('evidence.redone'))} />
      </HStack>
      <VStack
        style={{
          position: 'relative', width: '100%', aspectRatio: `${opened.width} / ${opened.height}`,
          maxWidth: `calc(${MOST_HEIGHT} * ${opened.width / opened.height})`,
        }}
      >
        <img src={opened.address} alt={t('evidence.photo', { name })} draggable={false} style={{ width: '100%', height: '100%' }} />
        {/* The list below says in words what is drawn here. */}
        <svg
          ref={surface}
          aria-hidden="true"
          data-testid="photo-surface"
          viewBox={`0 0 ${opened.width} ${opened.height}`}
          style={{
            position: 'absolute', inset: 0, width: '100%', height: '100%', userSelect: 'none',
            // One finger draws only with a tool that needs it. Two fingers always zoom.
            touchAction: isDrawing ? 'pinch-zoom' : 'auto',
            cursor: tool === 'look' ? 'auto' : 'crosshair',
          }}
          onPointerDown={(event) => { if (tool !== 'look') start(event); }}
          onPointerMove={(event) => {
            if (isOf(event)) {
              const to = placeIn(event.currentTarget.getBoundingClientRect(), event);
              setGesture((now) => now && { ...now, to });
            }
          }}
          onPointerUp={finish}
          onPointerCancel={() => setGesture(null)}
        >
          {shown().map((mark) => (
            <MarkShape
              key={mark.id}
              mark={mark}
              size={opened}
              isChosen={mark.id === chosen}
              onGrab={tool === 'look' ? (part, event) => { setChosen(mark.id); start(event, { id: mark.id, part }); } : undefined}
            />
          ))}
        </svg>
      </VStack>
      <MarkList marks={marks} chosen={chosen} placed={placed} onChoose={setChosen} onMove={move} onRemove={remove} />
    </VStack>
  );
}

const Swatch = ({ color }: { color: MarkColor }) => (
  <svg aria-hidden="true" width={SWATCH} height={SWATCH} viewBox="0 0 16 16">
    <circle cx="8" cy="8" r="7" fill={COLORS[color].fill} stroke="currentColor" />
  </svg>
);
