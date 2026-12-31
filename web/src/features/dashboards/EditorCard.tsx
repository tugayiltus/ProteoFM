import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Spinner } from '@astryxdesign/core/Spinner';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { ArrowsRightLeftIcon } from '@heroicons/react/24/outline';
import { useTranslation } from 'react-i18next';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { useSignedIn } from '../../shell/useSignedIn';
import { todayIn } from '../maintenance/maintenance';
import type { ReportItem } from '../reportCatalogue/catalogue';
import { useReportResult } from '../reportCatalogue/result';
import { DropZone } from '../workforce/DropZone';
import { CardFigures } from './CardFigures';
import { CardFrame } from './CardFrame';
import { CARD_ROWS, type DashboardCard } from './dashboards';
import { previewFilter, SIZES, stepsOf } from './draft';

const LEFT_BUTTON = 0;
const HANDLE = 24;

/** The figures of a card as it is now, also when nobody has saved it. */
function Preview({ card, report, name }: { card: DashboardCard; report: ReportItem; name: string }) {
  const { t } = useTranslation();
  const { organization } = useSignedIn();
  const { data, error } = useReportResult(report.id, previewFilter(card, report, todayIn(organization.timeZone)), card.dimension, 1);
  return (
    <>
      <ProblemBanner error={error} />
      {!data && !error && <Spinner label={t('common.loading')} />}
      {data && (
        <CardFigures
          card={card} report={report} name={name}
          answer={{ result: { ...data, rows: { ...data.rows, items: data.rows.items.slice(0, CARD_ROWS) } }, before: null }}
        />
      )}
      {card.comparesBefore && <Text type="supporting" color="secondary">{t('dashboards.beforeLater')}</Text>}
    </>
  );
}

interface Props {
  card: DashboardCard;
  report: ReportItem | undefined;
  position: number;
  count: number;
  /** Whether the server has refused something of this card. */
  isRefused: boolean;
  /** Whether the size changes the width here. On a narrow screen every card is as wide as the screen. */
  isWide: boolean;
  onMove: (to: number, button: HTMLElement) => void;
  onHold: (isHeld: boolean) => void;
  onDrop: () => void;
  onResize: (steps: number) => void;
  onChange: () => void;
  onRemove: () => void;
}

/** A card of the editor. Everything that the mouse can do by pulling has a button as well. */
export function EditorCard({ card, report, position, count, isRefused, isWide, onMove, onHold, onDrop, onResize, onChange, onRemove }: Props) {
  const { t } = useTranslation();
  const name = card.title ?? report?.name ?? t('reportResult.unknown');
  return (
    <DropZone onDrop={onDrop}>
      <CardFrame
        name={name}
        color={card.color}
        drag={{
          onDragStart: (event) => {
            // Firefox starts no drag without data.
            event.dataTransfer.setData('text/plain', name);
            onHold(true);
          },
          onDragEnd: () => onHold(false),
        }}
      >
        {isRefused && <Text role="alert"><Badge variant="error" label={t('dashboards.checkCard')} /></Text>}
        {report && !report.obstacle
          ? <Preview card={card} report={report} name={name} />
          : <Text>{t(`reportCatalogue.obstacle.${report?.obstacle ?? 'NotKept'}`)}</Text>}
        <VStack gap={1}>
          <Text type="supporting" color="secondary">
            {t('dashboards.placeAndSize', { position: position + 1, count, size: t(`dashboards.sizes.${card.size}`) })}
          </Text>
          <HStack gap={1} wrap="wrap" vAlign="center">
            <Button
              size="sm" label={t('dashboards.earlier')} isDisabled={position === 0}
              onClick={(event) => onMove(position - 1, event.currentTarget)}
            />
            <Button
              size="sm" label={t('dashboards.later')} isDisabled={position === count - 1}
              onClick={(event) => onMove(position + 1, event.currentTarget)}
            />
            <Button size="sm" label={t('dashboards.narrower')} isDisabled={card.size === SIZES[0]} onClick={() => onResize(-1)} />
            <Button size="sm" label={t('dashboards.wider')} isDisabled={card.size === SIZES[SIZES.length - 1]} onClick={() => onResize(1)} />
            {report && !report.obstacle && <Button size="sm" label={t('dashboards.changeCard')} onClick={onChange} />}
            <Button size="sm" label={t('dashboards.removeCard')} onClick={onRemove} />
            {isWide && (
              // Only for the mouse. The two buttons for the width are the way for everybody else.
              <HStack
                aria-hidden
                style={{ cursor: 'ew-resize' }}
                onMouseDown={(event) => {
                  const width = event.currentTarget.closest('[draggable]')?.getBoundingClientRect().width ?? 0;
                  if (event.button !== LEFT_BUTTON) {
                    return;
                  }

                  // The card itself must stay where it is.
                  event.preventDefault();
                  const start = event.clientX;
                  window.addEventListener('mouseup', (end) => onResize(stepsOf(card.size, width, end.clientX - start)), { once: true });
                }}
              >
                <ArrowsRightLeftIcon width={HANDLE} height={HANDLE} />
              </HStack>
            )}
          </HStack>
        </VStack>
      </CardFrame>
    </DropZone>
  );
}
