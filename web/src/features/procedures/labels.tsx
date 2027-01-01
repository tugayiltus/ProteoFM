import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { stateOf, type ProcedureItem, type ProcedureState } from './procedures';

const VARIANTS: Record<ProcedureState, BadgeProps['variant']> = { Draft: 'neutral', Published: 'success', Archived: 'neutral' };

export function ProcedureBadge({ procedure }: { procedure: ProcedureItem }) {
  const { t } = useTranslation();
  const state = stateOf(procedure);
  return <Badge variant={VARIANTS[state]} label={t(`procedures.state.${state}`)} />;
}

/** Where a procedure is meant to be used. It tells two procedures with the same title apart. */
export function Sector({ procedure: { sector, subSector }, language }: {
  procedure: Pick<ProcedureItem, 'sector' | 'subSector'>;
  /** The language of the sub sector when it is not the one of the interface. */
  language?: string;
}) {
  const { t } = useTranslation();
  return (
    <VStack gap={0}>
      <Text>{sector ? t(`procedures.sectors.${sector}`) : '–'}</Text>
      {subSector && <Text type="supporting" color="secondary"><span lang={language}>{subSector}</span></Text>}
    </VStack>
  );
}
