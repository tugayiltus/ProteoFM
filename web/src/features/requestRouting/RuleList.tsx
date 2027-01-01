import { createReorderable } from '@astryxdesign/core';
import { Badge } from '@astryxdesign/core/Badge';
import { Button } from '@astryxdesign/core/Button';
import { Heading } from '@astryxdesign/core/Heading';
import { List, ListItem } from '@astryxdesign/core/List';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { moveTo } from '../requestCatalog/form';
import { useFocusOnVisit } from '../requestCatalog/useFocusOnVisit';
import { MAX_RULES, newRule, rankOf, renumbered, type Rule } from './routing';

interface Props {
  rules: readonly Rule[];
  chosen: string | null;
  /** The rules with a fault. */
  faulty: readonly string[];
  onChoose: (id: string) => void;
  /** Without it the rules are only read. */
  onChange?: (rules: Rule[]) => void;
  /** Grows when the focus goes to the button that adds a rule. */
  addVisit?: number;
}

/** The rules in their order. A handle moves them by dragging, and by keyboard with words for a screen reader. */
export function RuleList({ rules, chosen, faulty, onChoose, onChange, addVisit = 0 }: Props) {
  const { t } = useTranslation();
  const addButton = useFocusOnVisit<HTMLButtonElement>(addVisit);
  return (
    <VStack gap={3}>
      <Heading level={3} accessibilityLevel={2}>{t('requestRouting.rules')}</Heading>
      <Text type="supporting" color="secondary">{t('requestRouting.orderHelp')}</Text>
      {rules.length === 0 && <Text color="secondary">{t('requestRouting.none')}</Text>}
      {rules.length > 0 && (
        <List
          aria-label={t('requestRouting.rules')}
          hasDividers
          {...(onChange && { reorderable: createReorderable({ onReorder: ({ key, to }) => onChange(renumbered(moveTo(rules, key, to))) }) })}
        >
          {rules.map((rule) => (
            <ListItem
              key={rule.id}
              itemKey={rule.id}
              label={rule.name.trim() || t('requestRouting.unnamed')}
              description={<Text type="supporting">{`${t('requestRouting.place', { order: rule.order })} · ${t('requestRouting.conditionCount', { count: rankOf(rule) })}`}</Text>}
              isSelected={rule.id === chosen}
              onClick={() => onChoose(rule.id)}
              {...(faulty.includes(rule.id) && { endContent: <Badge variant="warning" label={t('requestCatalog.fault')} /> })}
            />
          ))}
        </List>
      )}
      {onChange && (
        <HStack>
          <Button
            ref={addButton}
            label={t('requestRouting.add')}
            isDisabled={rules.length >= MAX_RULES}
            onClick={() => {
              // It shares the last place until somebody moves it, so a contradiction with a neighbour is found and not decided in silence.
              const rule = newRule(rules.at(-1)?.order ?? 1);
              onChange([...rules, rule]);
              onChoose(rule.id);
            }}
          />
        </HStack>
      )}
    </VStack>
  );
}
