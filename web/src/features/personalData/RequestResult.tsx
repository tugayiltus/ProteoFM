import { Badge } from '@astryxdesign/core/Badge';
import { HStack, VStack } from '@astryxdesign/core/Stack';
import { Text } from '@astryxdesign/core/Text';
import { useTranslation } from 'react-i18next';
import { useDates } from '../../shell/useDates';
import type { DataFieldState, DataRequest, OwnDataRequest } from './personalData';

const COLORS = { Open: 'warning', Approved: 'success', Rejected: 'error' } as const;

/** The state of a request, the reason of the decision, and what was cleared, waits or stays. */
export function RequestResult({ request }: { request: DataRequest | OwnDataRequest }) {
  const { t } = useTranslation();
  const dates = useDates();
  const { status, decidedAt, reason, fields } = request;
  const describe = ({ field, state, reason: why }: DataFieldState) => {
    const line = `${t(`personalData.field.${field}`)}: ${t(`personalData.state.${state}`)}`;
    return why ? `${line}. ${t(`personalData.why.${why}`)}` : line;
  };
  return (
    <VStack gap={1}>
      <HStack><Badge variant={COLORS[status]} label={t(`personalData.${status}`)} /></HStack>
      {decidedAt && <Text color="secondary">{dates.dateTime(decidedAt)}</Text>}
      {reason && <Text>{reason}</Text>}
      {fields.map((entry) => <Text key={entry.field} type="supporting">{describe(entry)}</Text>)}
    </VStack>
  );
}
