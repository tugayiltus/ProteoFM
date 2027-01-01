import { Card } from '@astryxdesign/core/Card';
import { ClickableCard } from '@astryxdesign/core/ClickableCard';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';

interface Props {
  name: string;
  value: string;
  /** What the value is based on. */
  note?: string;
  /** The records behind the figure. */
  href?: string;
  /** The list shows these records now. */
  isCurrent?: boolean;
}

/** One figure. With an address the whole card is a link whose name says the figure. */
export function FigureCard({ name, value, note, href, isCurrent = false }: Props) {
  const { t } = useTranslation();
  const content = (
    <VStack gap={1}>
      <Text type="supporting" color="secondary">{name}</Text>
      <Text type="display-3">{value}</Text>
      {note && <Text type="supporting" color="secondary">{note}</Text>}
    </VStack>
  );
  return href
    ? (
      <ClickableCard
        label={t('dashboard.figure', { name, count: value })}
        href={href}
        {...(isCurrent && { 'aria-current': 'true' as const, variant: 'muted' as const })}
      >
        {content}
      </ClickableCard>
    )
    : <Card>{content}</Card>;
}
