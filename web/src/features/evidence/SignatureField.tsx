import { Button } from '@astryxdesign/core/Button';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useId, useState, type PointerEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Choices } from './Choices';
import { inPixels, pathOf, placeIn } from './points';
import { begin, change, undo } from './steps';
import { INK_WIDTH, SIGNATURE_SIZE, isName, isSignature, type Stroke } from './strokes';

/** What a person gives as the signature. `pictureOfSignature` makes a file of the strokes. */
export type Signature = { kind: 'drawn'; strokes: readonly Stroke[] } | { kind: 'typed'; name: string };

const WAYS = ['drawn', 'typed'] as const satisfies readonly Signature['kind'][];
const NO_STROKES: readonly Stroke[] = [];

interface Props {
  /** The text that the person signs, in the words that are kept with the signature. */
  declaration: string;
  /** Gets the signature after each change, and null while there is none that counts. */
  onChange: (signature: Signature | null) => void;
}

/** Takes a drawn signature, or the typed name of a person who cannot draw. */
export function SignatureField({ declaration, onChange }: Props) {
  const { t } = useTranslation();
  const titleId = useId();
  const declarationId = useId();
  const [way, setWay] = useState<Signature['kind']>('drawn');
  const [steps, setSteps] = useState(() => begin(NO_STROKES));
  const [name, setName] = useState('');
  const [stroke, setStroke] = useState<{ pointer: number; points: Stroke } | null>(null);
  const strokes = steps.now;

  const tell = (next: Signature) => {
    const counts = next.kind === 'drawn' ? isSignature(next.strokes) : isName(next.name);
    onChange(counts ? next : null);
  };

  const draw = (next: typeof steps) => {
    setSteps(next);
    tell({ kind: 'drawn', strokes: next.now });
  };

  const choose = (next: Signature['kind']) => {
    setWay(next);
    setStroke(null);
    tell(next === 'drawn' ? { kind: next, strokes } : { kind: next, name: name.trim() });
  };

  const placeOf = (event: PointerEvent<SVGSVGElement>) => placeIn(event.currentTarget.getBoundingClientRect(), event);

  const start = (event: PointerEvent<SVGSVGElement>) => {
    // A second finger zooms the page, so what the first one began does not count.
    if (!event.isPrimary || event.button !== 0) {
      setStroke(null);
      return;
    }

    event.currentTarget.setPointerCapture(event.pointerId);
    setStroke({ pointer: event.pointerId, points: [placeOf(event)] });
  };

  const goOn = (event: PointerEvent<SVGSVGElement>) => {
    if (stroke?.pointer === event.pointerId) {
      const point = placeOf(event);
      setStroke((now) => now && { ...now, points: [...now.points, point] });
    }
  };

  const finish = (event: PointerEvent<SVGSVGElement>) => {
    if (stroke?.pointer === event.pointerId) {
      setStroke(null);
      draw(change(steps, [...strokes, stroke.points]));
    }
  };

  const drawn = stroke ? [...strokes, stroke.points] : strokes;
  const isTooShort = !stroke && strokes.length > 0 && !isSignature(strokes);
  return (
    <VStack gap={4} role="group" aria-labelledby={titleId} aria-describedby={declarationId}>
      <Text id={titleId} weight="bold">{t('evidence.signature.title')}</Text>
      <Text id={declarationId} style={{ whiteSpace: 'pre-wrap', overflowWrap: 'anywhere' }}>{declaration}</Text>
      <Text color="secondary">{t('evidence.signature.notQualified')}</Text>
      <Choices
        label={t('evidence.signature.way')}
        value={way}
        onChange={choose}
        options={WAYS.map((value) => ({ value, label: t(value === 'drawn' ? 'evidence.signature.draw' : 'evidence.signature.type') }))}
      />
      {way === 'typed' ? (
        <TextInput
          label={t('evidence.signature.name')}
          description={t('evidence.signature.nameHelp')}
          value={name}
          onChange={(next) => { setName(next); tell({ kind: 'typed', name: next.trim() }); }}
        />
      ) : (
        <VStack gap={2}>
          <Text>{t('evidence.signature.drawHelp')}</Text>
          <svg
            role="img"
            aria-label={t(strokes.length === 0 ? 'evidence.signature.fieldEmpty' : 'evidence.signature.fieldDrawn')}
            viewBox={`0 0 ${SIGNATURE_SIZE.width} ${SIGNATURE_SIZE.height}`}
            style={{
              width: '100%', height: 'auto', aspectRatio: `${SIGNATURE_SIZE.width} / ${SIGNATURE_SIZE.height}`,
              background: 'var(--color-background-surface)', color: 'var(--color-text-primary)',
              outline: 'var(--border-width) solid var(--color-border-emphasized)', borderRadius: 'var(--radius-element)',
              // One finger draws, two fingers zoom. Beside the field one finger scrolls the page.
              touchAction: 'pinch-zoom', cursor: 'crosshair', userSelect: 'none',
            }}
            onPointerDown={start}
            onPointerMove={goOn}
            onPointerUp={finish}
            onPointerCancel={() => setStroke(null)}
          >
            <path
              d={pathOf(drawn.map((line) => line.map((point) => inPixels(point, SIGNATURE_SIZE))))}
              fill="none"
              stroke="currentColor"
              strokeWidth={INK_WIDTH}
              strokeLinecap="round"
              strokeLinejoin="round"
            />
          </svg>
          <Text role="status">{isTooShort ? t('evidence.signature.tooShort') : ''}</Text>
          <HStack gap={2} wrap="wrap">
            <Button label={t('evidence.undo')} isDisabled={steps.past.length === 0} onClick={() => draw(undo(steps))} />
            <Button label={t('evidence.signature.clear')} isDisabled={strokes.length === 0} onClick={() => draw(change(steps, NO_STROKES))} />
          </HStack>
        </VStack>
      )}
    </VStack>
  );
}
