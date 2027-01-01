import { Badge } from '@astryxdesign/core/Badge';
import { Card } from '@astryxdesign/core/Card';
import { Grid, GridSpan } from '@astryxdesign/core/Grid';
import { Heading } from '@astryxdesign/core/Heading';
import { Link } from '@astryxdesign/core/Link';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import type { DragEvent, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { useWideScreen } from '../../shell/useWideScreen';
import type { DashboardCard } from './dashboards';

const COLUMNS = 4;
const NARROW_CARD = 280;
const SPANS: Readonly<Record<DashboardCard['size'], number>> = { Small: 1, Medium: 2, Wide: 3, Full: COLUMNS };
const TONES = { Accent: 'info', Good: 'success', Warning: 'warning', Critical: 'error' } as const;

/** Places the cards by their size. On a phone they stand below each other in the same order. */
export function CardGrid({ cards }: { cards: readonly { key: string; size: DashboardCard['size']; content: ReactNode }[] }) {
  const isWide = useWideScreen();
  return (
    <Grid columns={isWide ? COLUMNS : { minWidth: NARROW_CARD, max: 2 }} gap={3}>
      {cards.map(({ key, size, content }) => <GridSpan key={key} {...(isWide && { columns: SPANS[size] })}>{content}</GridSpan>)}
    </Grid>
  );
}

/** A card with its name, which leads to the report, and with its tone in words. */
export function CardFrame({ name, href, color, menu, drag, children }: {
  name: string;
  href?: string | null;
  color: DashboardCard['color'];
  /** What can be done with the card. */
  menu?: ReactNode;
  /** What happens when somebody pulls the card. */
  drag?: { onDragStart: (event: DragEvent) => void; onDragEnd: () => void };
  children: ReactNode;
}) {
  const { t } = useTranslation();
  return (
    <Card role="group" aria-label={name} {...(drag && { draggable: true, ...drag })}>
      <VStack gap={3}>
        <HStack gap={2} vAlign="start" justify="between">
          <HStack gap={2} wrap="wrap" vAlign="center">
            <Heading level={3} accessibilityLevel={2}>{href ? <Link href={href}>{name}</Link> : name}</Heading>
            {color !== 'Neutral' && <Badge variant={TONES[color]} label={t(`dashboards.color.${color}`)} />}
          </HStack>
          {menu}
        </HStack>
        {children}
      </VStack>
    </Card>
  );
}
