import { Banner } from '@astryxdesign/core/Banner';
import { Button } from '@astryxdesign/core/Button';
import { EmptyState } from '@astryxdesign/core/EmptyState';
import { Heading } from '@astryxdesign/core/Heading';
import { Selector } from '@astryxdesign/core/Selector';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { TextInput } from '@astryxdesign/core/TextInput';
import { useAnnounce } from '@astryxdesign/core/hooks';
import { useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { isConflict } from '../../api/queries';
import type { Permission } from '../../api/session';
import { ProblemBanner } from '../../shell/ProblemBanner';
import { UnsavedChanges } from '../../shell/UnsavedChanges';
import { useForm } from '../../shell/useForm';
import { useSignedIn } from '../../shell/useSignedIn';
import { oneOf } from '../assets/assets';
import type { ReportItem } from '../reportCatalogue/catalogue';
import { CardDialog } from './CardDialog';
import { CardGrid } from './CardFrame';
import { EditorCard } from './EditorCard';
import type { DashboardCard } from './dashboards';
import { MOST_CARDS, moved, resized, type DashboardContent } from './draft';
import { useWideScreen } from './useWideScreen';

/** The cards that an error of the server names, by their place in what was sent. */
const refusedCards = (error: unknown, cards: readonly DashboardCard[]) => (
  error instanceof ApiError
    ? cards.filter((_, index) => Object.keys(error.fields).some((name) => name.startsWith(`cards[${index}]`))).map(({ id }) => id)
    : []
);

interface Props {
  initial: DashboardContent;
  reports: readonly ReportItem[];
  onSave: (content: DashboardContent) => Promise<void>;
  /** Learns the newest version after a conflict and says whether that worked. The entries stay. */
  onCatchUp?: () => Promise<boolean>;
}

/** Name, circle of readers and cards of a dashboard. Nothing is sent before the person saves. */
export function DashboardEditor({ initial, reports, onSave, onCatchUp }: Props) {
  const { t } = useTranslation();
  const { permissions } = useSignedIn();
  const announce = useAnnounce({ hasReplace: true });
  const isWide = useWideScreen();
  const [start] = useState(initial);
  const [cards, setCards] = useState(start.cards);
  const [opened, setOpened] = useState<DashboardCard | 'new' | null>(null);
  const [refused, setRefused] = useState<readonly string[]>([]);
  const [isBehind, setIsBehind] = useState(false);
  const held = useRef<string | null>(null);
  const add = useRef<HTMLButtonElement>(null);
  const rights = [...new Set<Permission>([...permissions.map(({ permission }) => permission), ...(start.sharedWith ? [start.sharedWith] : [])])];
  const form = useForm({
    initial: { name: start.name, sharedWith: start.sharedWith ?? '' },
    required: ['name'],
    submit: async ({ name, sharedWith }) => {
      setRefused([]);
      setIsBehind(false);
      try {
        await onSave({ name: name.trim(), sharedWith: oneOf(rights, sharedWith), cards });
      } catch (error) {
        setRefused(refusedCards(error, cards));
        throw error;
      }
    },
  });
  const isUnsaved = !form.isPending && (form.isUnsaved || JSON.stringify(cards) !== JSON.stringify(start.cards));
  const nameOf = ({ title, reportId }: DashboardCard) => title ?? reports.find(({ id }) => id === reportId)?.name ?? t('reportResult.unknown');
  const move = (from: number, to: number) => {
    const card = cards[from];
    if (card && from !== to) {
      flushSync(() => setCards(moved(cards, from, to)));
      announce(t('dashboards.moved', { name: nameOf(card), position: to + 1, count: cards.length }));
    }
  };
  const replace = (card: DashboardCard) => {
    setCards((all) => all.map((one) => (one.id === card.id ? card : one)));
    setRefused((all) => all.filter((id) => id !== card.id));
  };
  const resize = (card: DashboardCard, steps: number) => {
    const size = resized(card.size, steps);
    if (size !== card.size) {
      replace({ ...card, size });
      announce(t('dashboards.resized', { name: nameOf(card), size: t(`dashboards.sizes.${size}`) }));
    }
  };
  const remove = (card: DashboardCard) => {
    setCards((all) => all.filter(({ id }) => id !== card.id));
    announce(t('dashboards.removed', { name: nameOf(card) }));
    // The button goes away with the card, so the focus needs another place.
    add.current?.focus();
  };
  const catchUp = async (learn: () => Promise<boolean>) => {
    if (await learn()) {
      form.reset();
      setIsBehind(true);
    }
  };
  const close = () => setOpened(null);
  const shared = form.field('sharedWith');
  return (
    <VStack gap={6}>
      {opened === null && <UnsavedChanges isUnsaved={isUnsaved} />}
      <form {...form.formProps}>
        <VStack gap={4}>
          <TextInput {...form.field('name')} label={t('locations.name')} />
          <Selector
            {...shared}
            value={shared.value || null}
            onChange={(value) => shared.onChange(value ?? '')}
            label={t('dashboards.shareWith')}
            description={t('dashboards.shareHelp')}
            placeholder={t('dashboards.private')}
            options={rights.map((value) => ({ value, label: t(`workflows.roles.permission.${value}`) }))}
            hasClear
            hasSearch
          />
        </VStack>
      </form>
      <VStack gap={3}>
        <HStack gap={3} wrap="wrap" vAlign="center">
          <Heading level={3} accessibilityLevel={2}>{t('dashboards.cards')}</Heading>
          <Button ref={add} label={t('dashboards.addCard')} onClick={() => setOpened('new')} isDisabled={cards.length >= MOST_CARDS} />
        </HStack>
        <Text type="supporting" color="secondary">{t(cards.length >= MOST_CARDS ? 'dashboards.full' : 'dashboards.editHelp')}</Text>
        {cards.length === 0 && <EmptyState title={t('dashboards.noCards')} />}
        <CardGrid
          cards={cards.map((card, position) => ({
            key: card.id,
            size: card.size,
            content: (
              <EditorCard
                card={card}
                report={reports.find(({ id }) => id === card.reportId)}
                position={position}
                count={cards.length}
                isRefused={refused.includes(card.id)}
                isWide={isWide}
                onMove={(to, button) => {
                  move(position, to);
                  // A card that moves in the page loses the focus.
                  button.focus();
                }}
                onHold={(isHeld) => {
                  held.current = isHeld ? card.id : null;
                }}
                onDrop={() => {
                  const from = cards.findIndex(({ id }) => id === held.current);
                  if (from >= 0) {
                    move(from, position);
                  }
                }}
                onResize={(steps) => resize(card, steps)}
                onChange={() => setOpened(card)}
                onRemove={() => remove(card)}
              />
            ),
          }))}
        />
      </VStack>
      {/* Beside the button that was pressed, because the top of a long dashboard is out of sight. */}
      <ProblemBanner
        error={form.error}
        endContent={isConflict(form.error) && onCatchUp ? (
          <Button
            label={t('dashboards.catchUp')}
            onClick={() => void catchUp(onCatchUp)}
          />
        ) : undefined}
      />
      {isBehind && <Banner role="status" status="info" container="card" title={t('dashboards.caughtUp')} />}
      <HStack gap={2}>
        <Button label={t('dashboards.save')} variant="primary" isLoading={form.isPending} onClick={() => void form.send()} />
      </HStack>
      {opened !== null && (
        <CardDialog
          card={opened === 'new' ? null : opened}
          reports={reports}
          isPageUnsaved={isUnsaved}
          onDone={(card) => {
            if (opened === 'new') {
              setCards((all) => [...all, card]);
              announce(t('dashboards.added', { name: nameOf(card) }));
            } else {
              replace(card);
            }

            close();
          }}
          onClose={close}
        />
      )}
    </VStack>
  );
}
