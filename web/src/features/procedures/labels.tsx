import { Badge, type BadgeProps } from '@astryxdesign/core/Badge';
import { VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { stateOf, type ProcedureItem, type ProcedureState } from './procedures';

const VARIANTS: Record<ProcedureState, BadgeProps['variant']> = { Draft: 'info', Published: 'success', Archived: 'neutral' };

export function ProcedureBadge({ procedure }: { procedure: ProcedureItem }) {
  const { t } = useTranslation();
  const state = stateOf(procedure);
  return <Badge variant={VARIANTS[state]} label={t(`procedures.state.${state}`)} />;
}

/** Where a procedure is meant to be used. It tells two procedures with the same title apart. */
export function Sector({ procedure: { sector, subSector } }: { procedure: Pick<ProcedureItem, 'sector' | 'subSector'> }) {
  const { t } = useTranslation();
  return (
    <VStack gap={0}>
      <Text>{sector ? t(`procedures.sectors.${sector}`) : '–'}</Text>
      {subSector && <Text type="supporting" color="secondary">{subSector}</Text>}
    </VStack>
  );
}
