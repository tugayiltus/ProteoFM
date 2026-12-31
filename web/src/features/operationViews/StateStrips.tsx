import { Heading } from '@astryxdesign/core/Heading';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import { CONDITION_COLORS } from '../reliability/stretches';
import { useFigures } from '../reportCatalogue/useFigures';
import type { OperationColumn, OperationRow, OperationView } from './operationViews';

/** The units of the drawing. It is stretched to the width of the page. */
const WIDTH = 100;
const HEIGHT = 12;
const KEY_WIDTH = 16;
/** A stop of minutes in a range of weeks still has to be seen. */
const SHORTEST = 0.4;
const MINUTE = 60_000;

/** Each state has its own height beside its color, and unknown time is an empty frame, because nothing is known to fill it with. */
const STATES = [
  { term: 'AssetRunning', color: CONDITION_COLORS.Running, height: HEIGHT },
  { term: 'AssetPlannedStop', color: CONDITION_COLORS.PlannedStop, height: HEIGHT / 2 },
  { term: 'AssetUnplannedStop', color: CONDITION_COLORS.UnplannedStop, height: (HEIGHT * 3) / 4 },
  { term: 'AssetUnknown', color: null, height: HEIGHT },
] as const;
type State = (typeof STATES)[number];

interface Stretch { key: string; state: State; from: string; until: string }

function Mark({ state: { color, height }, x, width, title }: { state: State; x: number; width: number; title?: string }) {
  return (
    <rect
      x={x} y={HEIGHT - height} width={width} height={height} vectorEffect="non-scaling-stroke"
      {...(color ? { fill: color } : { fill: 'transparent', stroke: 'var(--color-border-emphasized)', strokeDasharray: 3 })}
    >
      {title && <title>{title}</title>}
    </rect>
  );
}

/** The states of each asset one after the other, on the clock of its site. The table below holds the same times. */
export function StateStrips({ view: { columns, rows } }: { view: OperationView }) {
  const { t } = useTranslation();
  const { timeZone: ownZone, dateTimeIn } = useDates();
  const { amount } = useFigures();
  const cellOf = (row: OperationRow, id: OperationColumn['id']) => row.cells[columns.findIndex((column) => column.id === id)] ?? {};
  // Two assets can have the same name, so the key of a row tells them apart. It starts with the one of the asset.
  const assetOf = ({ key }: OperationRow) => key.split('|')[0] ?? key;
  const assets = [...new Set(rows.items.map(assetOf))].flatMap((asset) => {
    const own = rows.items.filter((row) => assetOf(row) === asset);
    const stretches = own.flatMap<Stretch>((row) => {
      const state = STATES.find(({ term }) => term === cellOf(row, 'Condition').term);
      const [from, until] = [cellOf(row, 'FromAt').at, cellOf(row, 'UntilAt').at];
      return state && from && until ? [{ key: row.key, state, from, until }] : [];
    });
    const [head, first, last] = [own[0], stretches[0], stretches.at(-1)];
    return head && first && last
      ? [{ asset, stretches, first, last, zone: head.timeZone ?? ownZone, name: [cellOf(head, 'Asset').text, cellOf(head, 'Site').text].filter(Boolean).join(' · ') }]
      : [];
  });
  const lengthOf = ({ from, until }: Pick<Stretch, 'from' | 'until'>) => Date.parse(until) - Date.parse(from);
  return (
    <VStack gap={4}>
      <VStack gap={1}>
        <Heading level={3} accessibilityLevel={2}>{t('operationViews.strips.title')}</Heading>
        {rows.total > rows.items.length && <Text type="supporting" color="secondary">{t('operationViews.thisPage')}</Text>}
      </VStack>
      {assets.map(({ asset, name, stretches, first, last, zone }) => {
        const whole = lengthOf({ from: first.from, until: last.until });
        const shares = STATES.map((state) => {
          const minutes = stretches.filter((one) => one.state === state).reduce((sum, one) => sum + lengthOf(one), 0) / MINUTE;
          return { state, minutes, text: t('dashboard.figure', { name: t(`operationViews.term.${state.term}`), count: amount(minutes, 'Minutes') }) };
        }).filter(({ minutes }) => minutes > 0);
        return (
          <VStack key={asset} gap={1}>
            <Text weight="semibold">{name}</Text>
            <svg
              role="img" aria-label={t('operationViews.strips.of', { asset: name, states: shares.map(({ text }) => text).join(', ') })}
              viewBox={`0 0 ${WIDTH} ${HEIGHT}`} preserveAspectRatio="none" style={{ width: '100%', height: 'var(--spacing-6)' }}
            >
              {whole > 0 && stretches.map((stretch) => {
                const width = Math.max((lengthOf(stretch) * WIDTH) / whole, SHORTEST);
                const start = (lengthOf({ from: first.from, until: stretch.from }) * WIDTH) / whole;
                return (
                  <Mark
                    key={stretch.key} state={stretch.state} x={Math.min(start, WIDTH - width)} width={width}
                    title={t('operationViews.strips.mark', {
                      state: t(`operationViews.term.${stretch.state.term}`), from: dateTimeIn(zone, stretch.from), to: dateTimeIn(zone, stretch.until),
                    })}
                  />
                );
              })}
            </svg>
            <HStack hAlign="between" gap={3} wrap="wrap">
              <Text type="supporting" color="secondary">{dateTimeIn(zone, first.from)}</Text>
              <Text type="supporting" color="secondary">{dateTimeIn(zone, last.until)}</Text>
            </HStack>
            <HStack gap={3} wrap="wrap">
              {shares.map(({ state, text }) => (
                <HStack key={state.term} gap={1} vAlign="center">
                  <svg aria-hidden viewBox={`0 0 ${KEY_WIDTH} ${HEIGHT}`} width={KEY_WIDTH} height={HEIGHT}><Mark state={state} x={0} width={KEY_WIDTH} /></svg>
                  <Text type="supporting">{text}</Text>
                </HStack>
              ))}
            </HStack>
          </VStack>
        );
      })}
    </VStack>
  );
}
